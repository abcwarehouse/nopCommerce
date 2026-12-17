using Autofac;
using Nop.Core.Configuration;
using Nop.Core.Infrastructure;
using Nop.Plugin.Misc.AbcFrontend.Services;
using Nop.Services.Tax;
using Microsoft.Extensions.DependencyInjection;
using Nop.Services.Orders;
using Microsoft.Extensions.Configuration;               // IConfiguration
using Microsoft.AspNetCore.Builder;                     // IApplicationBuilder
using Microsoft.AspNetCore.Mvc;                         // MvcOptions

namespace Nop.Plugin.Misc.AbcFrontend.Infrastructure
{
    /// <summary>
    /// Dependency registrar
    /// </summary>
    public class NopStartup : INopStartup
    {
        public void ConfigureServices(IServiceCollection services, IConfiguration configuration)
        {
            services.AddScoped<IWarrantyService, WarrantyService>();

            // Reject angle brackets and malformed emails on storefront requests (see StorefrontInputFilter)
            services.Configure<MvcOptions>(options =>
            {
                options.Filters.Add<Nop.Plugin.Misc.AbcFrontend.Infrastructure.StorefrontInputFilter>();
            });
        }

        public int Order => 2;
        
        public void Configure(IApplicationBuilder application) {}
    }
}
