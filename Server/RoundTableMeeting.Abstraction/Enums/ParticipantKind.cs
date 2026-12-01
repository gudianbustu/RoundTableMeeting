using System.Text.Json.Serialization;

namespace RoundTableMeeting.Abstraction.Enums;

/// <summary>参会者类别的取值。</summary>
[JsonConverter(typeof(JsonStringEnumConverter<ParticipantKind>))]
public enum ParticipantKind
{
    /// <summary>真人。</summary>
    [JsonStringEnumMemberName("human")] Human,
    /// <summary>以 Agent 身份加入会议的参会者。</summary>
    [JsonStringEnumMemberName("agent")] Agent
}
