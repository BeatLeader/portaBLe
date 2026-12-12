using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using System.Net;

namespace portaBLe.Areas.Local;

// The pages that run commands, only for the computer portaBLe runs on. They must never be public:
// - only a computer with a .local-pages file builds them, and they're never published (portaBLe.csproj)
// - they have no address outside of the Development environment
// - they only answer this computer (LocalOnlyFilter)
public static class LocalPages
{
    public static void Add(WebApplicationBuilder builder)
    {
        bool enabled = builder.Environment.IsDevelopment();
        if (enabled) builder.Services.AddSingleton<CommandRunner>();
        builder.Services.AddRazorPages(options =>
        {
            options.Conventions.AddAreaFolderApplicationModelConvention("Local", "/", page => page.Filters.Add(new LocalOnlyFilter()));
            if (!enabled) options.Conventions.AddAreaFolderRouteModelConvention("Local", "/", page => page.Selectors.Clear());
        });
    }
}

// Not found for requests of another computer, through a proxy (they come from this computer too), or to another host name
public class LocalOnlyFilter : IResourceFilter
{
    private static readonly string[] ProxyHeaders = { "Forwarded", "X-Forwarded-For", "X-Forwarded-Host", "X-Forwarded-Proto", "X-Real-IP", "Via" };

    public void OnResourceExecuting(ResourceExecutingContext context)
    {
        if (!IsLocal(context.HttpContext)) context.Result = new NotFoundResult();
    }

    public void OnResourceExecuted(ResourceExecutedContext context) { }

    private static bool IsLocal(HttpContext http) =>
        http.Connection.RemoteIpAddress is { } address && IPAddress.IsLoopback(address)
        && (http.Request.Host.Host == "localhost" || (IPAddress.TryParse(http.Request.Host.Host, out var host) && IPAddress.IsLoopback(host)))
        && !ProxyHeaders.Any(http.Request.Headers.ContainsKey);
}
