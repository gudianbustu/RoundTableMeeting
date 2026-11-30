using RoundTableMeeting.Abstraction.Contracts.RealtimeChat;
namespace RoundTableMeeting.Abstraction.Services;

/// <summary>表示一次在途的会议共享访问；释放后允许等待中的独占操作继续。</summary>
public interface IMeetingRealtimeSharedLease : IDisposable { }
