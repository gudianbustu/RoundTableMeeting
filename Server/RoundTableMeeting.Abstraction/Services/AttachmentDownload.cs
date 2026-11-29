using RoundTableMeeting.Abstraction.Contracts.RealtimeChat;
namespace RoundTableMeeting.Abstraction.Services;

/// <summary>附件下载。</summary>
/// <param name="Content">用于读取上传内容的数据流。</param>
/// <param name="Name">名称。</param>
/// <param name="MediaType">媒体类型。</param>
/// <param name="SizeBytes">大小字节数。</param>
public sealed record AttachmentDownload(Stream Content, string Name, string MediaType, long SizeBytes);
