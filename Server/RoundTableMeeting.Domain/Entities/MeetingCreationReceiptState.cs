namespace RoundTableMeeting.Domain.Entities;

/// <summary>识别重复创建会议请求的回执状态的取值。</summary>
public enum MeetingCreationReceiptState {
    /// <summary>处于活动状态。</summary>
    Active,
    /// <summary>已删除。</summary>
    Deleted }
