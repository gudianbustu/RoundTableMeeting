using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Mvc.ModelBinding;
namespace RoundTableMeeting.RealtimeChat;

/// <summary>流式上传特性。</summary>
[AttributeUsage(AttributeTargets.Method)]
public sealed class StreamingUploadAttribute : Attribute, IResourceFilter
{
    /// <inheritdoc/>
    public void OnResourceExecuting(ResourceExecutingContext context)
    {
        context.ValueProviderFactories.RemoveType<FormValueProviderFactory>();
        context.ValueProviderFactories.RemoveType<FormFileValueProviderFactory>();
        context.ValueProviderFactories.RemoveType<JQueryFormValueProviderFactory>();
    }
    /// <inheritdoc/>
    public void OnResourceExecuted(ResourceExecutedContext context) { }
}
