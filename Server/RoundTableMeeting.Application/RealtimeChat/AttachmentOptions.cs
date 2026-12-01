using System.ComponentModel.DataAnnotations;
namespace RoundTableMeeting.Application.RealtimeChat;
/// <summary>配置附件的运行参数。</summary>
public sealed class AttachmentOptions
{
    /// <summary>从配置中读取本组选项时使用的节名称。</summary>
    public const string SectionName = "Attachment";
    /// <summary>单个文件允许的最大字节数。</summary>
    [Range(1, long.MaxValue)] public long MaxFileBytes { get; set; } = 100_000_000;
    /// <summary>附件存储根目录。</summary>
    public string RootPath { get; set; } = "App_Data/attachments";
}
