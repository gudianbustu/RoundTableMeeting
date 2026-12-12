namespace RoundTableMeeting.Scene.Sdk;

/// <summary>当前房间公屏消息的文字快照。</summary>
/// <param name="Author">发送时的作者显示名称。</param>
/// <param name="Content">消息原文。</param>
public sealed record ScenePublicMessage(string Author, string Content);
