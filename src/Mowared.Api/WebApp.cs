namespace Mowared.Api;

/// <summary>Serves the built React app (web/) from the API, so both share one address and one strict cookie.</summary>
public static class WebApp
{
    // Everything comes from our own address. This is a second barrier if supplier text ever reached the page as HTML.
    private const string ContentPolicy =
        "default-src 'self'; script-src 'self'; style-src 'self'; img-src 'self' data:; font-src 'self'; connect-src 'self'; " +
        "object-src 'none'; base-uri 'none'; form-action 'self'; frame-ancestors 'none'";

    private static readonly string[] ServerPaths = ["/api", "/openapi", "/swagger", "/health"];

    private static bool IsServerPath(PathString path) => ServerPaths.Any(p => path.StartsWithSegments(p));

    public static void UseSecurityHeaders(this WebApplication app) => app.Use((http, next) =>
    {
        var headers = http.Response.Headers;
        headers.XContentTypeOptions = "nosniff";
        headers["Referrer-Policy"] = "no-referrer";
        // Swagger UI needs inline scripts. It only exists in Development.
        if (!http.Request.Path.StartsWithSegments("/swagger")) headers.ContentSecurityPolicy = ContentPolicy;
        // Prices and quotes must not stay in a shared computer's browser cache.
        if (http.Request.Path.StartsWithSegments("/api")) headers.CacheControl = "no-store";
        return next(http);
    });

    /// <summary>Page addresses such as /requests/1 return the app. Unknown API addresses stay a 404.</summary>
    public static void MapWebApp(this WebApplication app) =>
        app.MapFallback(async (HttpContext http, IWebHostEnvironment environment) =>
        {
            var page = environment.WebRootFileProvider.GetFileInfo("index.html");
            if (IsServerPath(http.Request.Path) || !HttpMethods.IsGet(http.Request.Method) || !page.Exists)
                return Results.NotFound();
            http.Response.Headers.CacheControl = "no-cache"; // the page names the current script files
            return Results.Stream(page.CreateReadStream(), "text/html; charset=utf-8");
        }).AllowAnonymous();
}
