using RoundTableMeeting.Abstraction.Contracts.RealtimeChat;
namespace RoundTableMeeting.Abstraction.Services;

public interface IMeetingRealtimeExclusiveLease : IDisposable { void CommitClosed(); }
