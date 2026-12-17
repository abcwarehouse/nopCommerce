using System;
using System.Collections;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.Extensions.Logging;

namespace Nop.Plugin.Misc.AbcFrontend.Infrastructure
{
    /// <summary>
    /// Rejects storefront requests whose bound values contain '&lt;' or '&gt;', or whose email
    /// fields are not plain email addresses. Passwords and the admin area are not checked.
    /// This is a defence-in-depth layer; output encoding and the WAF remain the primary controls.
    /// </summary>
    public class StorefrontInputFilter : IAsyncActionFilter
    {
        private const int MaxDepth = 4;
        private const int MaxCollectionItems = 200;

        // Local part: RFC 5322 "atext" characters only (no quotes, parentheses, semicolons, commas,
        // backslashes, spaces or angle brackets). Domain: dot-separated labels with a 2+ letter TLD.
        private static readonly Regex EmailRegex = new(
            @"^[A-Za-z0-9!#$%&'*+/=?^_`{|}~\-]+(\.[A-Za-z0-9!#$%&'*+/=?^_`{|}~\-]+)*@([A-Za-z0-9](?:[A-Za-z0-9\-]*[A-Za-z0-9])?\.)+[A-Za-z]{2,}$",
            RegexOptions.Compiled | RegexOptions.CultureInvariant);

        private static readonly ConcurrentDictionary<Type, PropertyInfo[]> PropertyCache = new();

        private readonly ILogger<StorefrontInputFilter> _logger;

        public StorefrontInputFilter(ILogger<StorefrontInputFilter> logger)
        {
            _logger = logger;
        }

        public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
        {
            // Admin product descriptions legitimately contain HTML, so the admin area is excluded.
            var area = context.RouteData.Values["area"]?.ToString();
            if (string.Equals(area, "Admin", StringComparison.OrdinalIgnoreCase))
            {
                await next();
                return;
            }

            // The event survey round-trips admin-written HTML (description, header) in hidden fields, so it
            // validates only the visitor-entered fields itself (see SurveyInputValidator).
            if (context.ActionDescriptor is ControllerActionDescriptor controllerDescriptor &&
                (controllerDescriptor.ControllerTypeInfo.Namespace ?? string.Empty)
                    .StartsWith("Nop.Plugin.Misc.AbcEventSurveys", StringComparison.Ordinal))
            {
                await next();
                return;
            }

            foreach (var argument in context.ActionArguments)
            {
                // Passwords are hashed and never echoed back, so they are not checked.
                if (IsPasswordField(argument.Key))
                    continue;

                var problem = FindProblem(argument.Key, argument.Value, 0);
                if (problem == null)
                    continue;

                var request = context.HttpContext.Request;
                _logger.LogWarning(
                    "Rejected storefront input: {Reason} at {Field} from {Ip} for {Method} {Path}",
                    problem.Value.Reason, problem.Value.Field, context.HttpContext.Connection.RemoteIpAddress,
                    request.Method, request.Path);

                context.Result = new ContentResult
                {
                    StatusCode = StatusCodes.Status400BadRequest,
                    ContentType = "text/plain",
                    Content = "Please remove the < and > characters from your entry and try again."
                };
                return;
            }

            await next();
        }

        private static (string Field, string Reason)? FindProblem(string name, object value, int depth)
        {
            if (value == null || depth > MaxDepth)
                return null;

            if (value is string text)
            {
                if (text.IndexOfAny(new[] { '<', '>' }) >= 0)
                    return (name, "angle brackets");

                // Control characters (such as NUL) have no place in form text; tabs and line breaks are fine.
                if (text.Any(c => char.IsControl(c) && c != '\t' && c != '\r' && c != '\n'))
                    return (name, "control characters");

                if (name.Contains("email", StringComparison.OrdinalIgnoreCase) &&
                    text.Length > 0 && !EmailRegex.IsMatch(text.Trim()))
                    return (name, "invalid email format");

                return null;
            }

            // Skip framework and file types; only inspect values that are part of the request model.
            var type = value.GetType();
            if (type.IsPrimitive || type.IsEnum || value is IFormFile || value is Stream)
                return null;

            if (value is IEnumerable enumerable)
            {
                var count = 0;
                foreach (var item in enumerable)
                {
                    if (++count > MaxCollectionItems)
                        break;

                    var problem = FindProblem(name, item, depth + 1);
                    if (problem != null)
                        return problem;
                }
                return null;
            }

            var ns = type.Namespace ?? string.Empty;
            if (ns.StartsWith("System", StringComparison.Ordinal) || ns.StartsWith("Microsoft", StringComparison.Ordinal))
                return null;

            foreach (var property in GetProperties(type))
            {
                if (IsPasswordField(property.Name))
                    continue;

                object propertyValue;
                try
                {
                    propertyValue = property.GetValue(value);
                }
                catch
                {
                    continue;
                }

                var problem = FindProblem(property.Name, propertyValue, depth + 1);
                if (problem != null)
                    return problem;
            }

            return null;
        }

        // Password, ConfirmPassword, OldPassword, NewPassword, etc. Any character set and length is allowed.
        private static bool IsPasswordField(string name)
        {
            return name.Contains("password", StringComparison.OrdinalIgnoreCase);
        }

        private static PropertyInfo[] GetProperties(Type type)
        {
            return PropertyCache.GetOrAdd(type, t => t
                .GetProperties(BindingFlags.Public | BindingFlags.Instance)
                .Where(p => p.CanRead && p.GetIndexParameters().Length == 0)
                .ToArray());
        }
    }
}
