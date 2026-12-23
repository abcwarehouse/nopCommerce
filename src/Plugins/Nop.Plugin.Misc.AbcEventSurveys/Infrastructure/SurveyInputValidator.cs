using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Nop.Plugin.Misc.AbcEventSurveys.Models;

namespace Nop.Plugin.Misc.AbcEventSurveys.Infrastructure
{
    /// <summary>
    /// Checks only the values a visitor types into the survey. Hidden fields that carry admin-written
    /// HTML (header, description, terms) are not checked.
    /// </summary>
    public static class SurveyInputValidator
    {
        private const string AngleBracketMessage = "Please remove the < and > characters from this entry.";
        private const string EmailMessage = "Please enter a valid email address.";

        // Local part: RFC 5322 "atext" characters only (no quotes, parentheses, semicolons, commas,
        // backslashes, spaces or angle brackets). Domain: dot-separated labels with a 2+ letter TLD.
        private static readonly Regex EmailRegex = new(
            @"^[A-Za-z0-9!#$%&'*+/=?^_`{|}~\-]+(\.[A-Za-z0-9!#$%&'*+/=?^_`{|}~\-]+)*@([A-Za-z0-9](?:[A-Za-z0-9\-]*[A-Za-z0-9])?\.)+[A-Za-z]{2,}$",
            RegexOptions.Compiled | RegexOptions.CultureInvariant);

        public static void Validate(SurveyPageModel model, ModelStateDictionary modelState)
        {
            AddIfBracketed(modelState, nameof(model.FirstName), model.FirstName);
            AddIfBracketed(modelState, nameof(model.LastName), model.LastName);
            AddIfBracketed(modelState, nameof(model.Phone), model.Phone);
            AddIfBracketed(modelState, nameof(model.TrafficSource), model.TrafficSource);
            AddIfBracketed(modelState, nameof(model.TrafficMedium), model.TrafficMedium);

            if (!string.IsNullOrWhiteSpace(model.Email))
            {
                if (model.Email.IndexOfAny(new[] { '<', '>' }) >= 0)
                    modelState.AddModelError(nameof(model.Email), AngleBracketMessage);
                else if (!EmailRegex.IsMatch(model.Email.Trim()))
                    modelState.AddModelError(nameof(model.Email), EmailMessage);
            }

            if (model.CustomFields == null)
                return;

            for (var i = 0; i < model.CustomFields.Count; i++)
            {
                AddIfBracketed(modelState,
                    $"{nameof(model.CustomFields)}[{i}].{nameof(SurveyCustomFieldInputModel.Value)}",
                    model.CustomFields[i]?.Value);
            }
        }

        private static void AddIfBracketed(ModelStateDictionary modelState, string key, string value)
        {
            if (!string.IsNullOrEmpty(value) && value.IndexOfAny(new[] { '<', '>' }) >= 0)
                modelState.AddModelError(key, AngleBracketMessage);
        }
    }
}
