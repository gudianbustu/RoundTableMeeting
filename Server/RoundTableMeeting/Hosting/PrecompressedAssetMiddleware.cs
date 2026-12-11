using Microsoft.Net.Http.Headers;

namespace RoundTableMeeting.Hosting;

/// <summary>为主站静态脚本和样式协商发布时生成的压缩文件。</summary>
/// <param name="next">处理其他请求及原始文件的后续中间件。</param>
/// <param name="environment">提供主站发布文件的宿主环境。</param>
internal sealed class PrecompressedAssetMiddleware(RequestDelegate next, IWebHostEnvironment environment)
{
    /// <summary>按客户端接受的编码返回静态资源。</summary>
    /// <param name="context">本次资源请求的上下文。</param>
    public async Task InvokeAsync(HttpContext context)
    {
        var request = context.Request;
        var path = request.Path.Value;
        var extension = Path.GetExtension(path);
        if ((!HttpMethods.IsGet(request.Method) && !HttpMethods.IsHead(request.Method)) ||
            !request.Path.StartsWithSegments("/assets") || extension is not (".js" or ".css") ||
            !environment.WebRootFileProvider.GetFileInfo(path!).Exists)
        {
            await next(context);
            return;
        }

        context.Response.Headers.AppendCommaSeparatedValues(HeaderNames.Vary, HeaderNames.AcceptEncoding);
        var accepted = request.GetTypedHeaders().AcceptEncoding;
        double? Quality(string name)
        {
            var item = accepted.FirstOrDefault(value => value.Value.Equals(name, StringComparison.OrdinalIgnoreCase));
            return item is null ? null : item.Quality ?? 1;
        }

        var wildcard = Quality("*");
        var identity = Quality("identity") ?? (wildcard == 0 ? 0 : (double?)null);
        var variants = new[] { (Encoding: "br", Suffix: ".br"), (Encoding: "gzip", Suffix: ".gz") };
        foreach (var variant in variants.Select(v => (v.Encoding, v.Suffix, Weight: Quality(v.Encoding) ?? wildcard ?? 0))
                     .Where(v => v.Weight > 0 && v.Weight >= (identity ?? 0)).OrderByDescending(v => v.Weight))
        {
            var file = environment.WebRootFileProvider.GetFileInfo(path + variant.Suffix);
            if (!file.Exists || file.PhysicalPath is null) continue;
            context.Response.Headers.ContentEncoding = variant.Encoding;
            var etag = new EntityTagHeaderValue($"\"{variant.Encoding}-{file.LastModified.UtcTicks:x}-{file.Length:x}\"");
            await Results.File(file.PhysicalPath, extension == ".js" ? "text/javascript" : "text/css",
                lastModified: file.LastModified, entityTag: etag, enableRangeProcessing: true).ExecuteAsync(context);
            return;
        }

        if (identity == 0)
        {
            context.Response.StatusCode = StatusCodes.Status406NotAcceptable;
            return;
        }
        await next(context);
    }
}
