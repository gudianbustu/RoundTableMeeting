namespace RoundTableMeeting.Scene.Sdk;

/// <summary>扩展在产生新发件记录的事务成功提交后通知宿主。</summary>
public interface ISceneOutboxNotifications
{
    /// <summary>通知宿主重新交接本扩展的待投递记录。</summary>
    event Action? OutboxChanged;
}
