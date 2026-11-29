using System.Text.Json.Serialization;
namespace RoundTableMeeting.Abstraction.Contracts.RealtimeChat;
/// <summary>消息发送者类别的取值。</summary>
[JsonConverter(typeof(JsonStringEnumConverter<MessageAuthorKind>))]
public enum MessageAuthorKind {
    /// <summary>真人。</summary>
    [JsonStringEnumMemberName("human")] Human,
    /// <summary>消息由 Agent 发送。</summary>
    [JsonStringEnumMemberName("agent")] Agent,
    /// <summary>系统。</summary>
    [JsonStringEnumMemberName("system")] System }
