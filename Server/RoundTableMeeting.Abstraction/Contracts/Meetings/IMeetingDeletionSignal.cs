namespace RoundTableMeeting.Abstraction.Services;

/// <summary>通知后台服务有会议删除工作待处理。</summary>
public interface IMeetingDeletionSignal
{
    /// <summary>唤醒等待会议删除进度的处理程序。</summary>
    void Notify();
}
