using Microsoft.AspNetCore.Mvc;

namespace RoundTableMeeting.Errors;

/// <summary>
/// 创建并写入统一的问题详情响应
/// </summary>
public static class ApiProblemDetailsWriter
{
    /// <summary>
    /// 创建问题详情 MVC 响应结果
    /// </summary>
    /// <param name="context">本次操作的调用上下文。</param>
    /// <param name="status">状态。</param>
    /// <param name="code">代码。</param>
    /// <param name="errors">错误列表。</param>
    /// <returns>包含构造 HTTP 错误响应结果的 HTTP 响应。</returns>
    public static IActionResult CreateResult(HttpContext context, int status, string code, IReadOnlyDictionary<string, string[]>? errors = null)
        => new ObjectResult(ProblemDetailsFactory.Create(context, status, code, errors))
        {
            StatusCode = status,
            ContentTypes = { "application/problem+json" }
        };

    /// <summary>
    /// 创建模型校验失败的 MVC 响应结果
    /// </summary>
    /// <param name="context">本次操作的调用上下文。</param>
    /// <param name="modelState">包含绑定与校验错误的模型状态。</param>
    /// <returns>包含构造输入校验失败的 HTTP 响应结果的 HTTP 响应。</returns>
    public static IActionResult CreateValidationResult(HttpContext context, Microsoft.AspNetCore.Mvc.ModelBinding.ModelStateDictionary modelState)
        => new ObjectResult(ProblemDetailsFactory.CreateValidation(context, modelState))
        {
            StatusCode = StatusCodes.Status400BadRequest,
            ContentTypes = { "application/problem+json" }
        };

    /// <summary>
    /// 将问题详情异步写入 HTTP 响应
    /// </summary>
    /// <param name="context">本次操作的调用上下文。</param>
    /// <param name="status">状态。</param>
    /// <param name="code">代码。</param>
    /// <param name="errors">错误列表。</param>
    public static Task WriteAsync(HttpContext context, int status, string code, IReadOnlyDictionary<string, string[]>? errors = null)
    {
        var problem = ProblemDetailsFactory.Create(context, status, code, errors);
        context.Response.StatusCode = status;
        return Results.Json(problem, contentType: "application/problem+json").ExecuteAsync(context);
    }
}
