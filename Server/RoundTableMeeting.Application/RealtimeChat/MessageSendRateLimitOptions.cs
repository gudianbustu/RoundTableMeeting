using System.ComponentModel.DataAnnotations;
namespace RoundTableMeeting.Application.RealtimeChat;

public sealed class MessageSendRateLimitOptions
{
    [Range(1, 3600)] public int WindowSeconds { get; set; } = 60;
    [Range(1, int.MaxValue)] public int PerUserLimit { get; set; } = 120;
    [Range(1, int.MaxValue)] public int PerParticipantLimit { get; set; } = 60;
    [Range(1, int.MaxValue)] public int PerSourceLimit { get; set; } = 200;
}
