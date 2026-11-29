using System.Text;
using RoundTableMeeting.Domain.Enums;

namespace RoundTableMeeting.Domain.Entities;

/// <summary>会议。</summary>
public sealed class Meeting : BaseEntity
{
    /// <summary>名称。</summary>
    public string Name { get; private set; } = string.Empty;
    /// <summary>说明。</summary>
    public string? Description { get; private set; }
    /// <summary>创建信息哈希值。</summary>
    public string? CreationInformationHash { get; private set; }
    /// <summary>创建者用户标识。</summary>
    public Guid CreatorUserId { get; private set; }
    /// <summary>入会码。</summary>
    public Guid MeetingCode { get; private set; }
    /// <summary>生命周期状态。</summary>
    public MeetingLifecycleState LifecycleState { get; private set; }
    /// <summary>创建时间（UTC）。</summary>
    public DateTimeOffset CreatedAtUtc { get; private set; }

    /// <summary>初始化会议。</summary>
    public Meeting() { }
    private Meeting(string name, string? description, Guid creatorUserId, Guid meetingCode, DateTimeOffset createdAtUtc)
    {
        Name = NormalizeName(name);
        Description = NormalizeDescription(description);
        CreatorUserId = creatorUserId == Guid.Empty ? throw new ArgumentException("Creator is required.", nameof(creatorUserId)) : creatorUserId;
        MeetingCode = meetingCode == Guid.Empty ? throw new ArgumentException("Meeting code is required.", nameof(meetingCode)) : meetingCode;
        CreatedAtUtc = createdAtUtc;
        LifecycleState = MeetingLifecycleState.Active;
    }
    /// <summary>创建记录。</summary>
    /// <param name="name">目标名称。</param>
    /// <param name="description">说明。</param>
    /// <param name="creatorUserId">创建者用户标识。</param>
    /// <param name="createdAtUtc">创建时间（UTC）。</param>
    /// <returns>会议。</returns>
    public static Meeting Create(string name, string? description, Guid creatorUserId, DateTimeOffset createdAtUtc)
        => new(name, description, creatorUserId, Guid.NewGuid(), createdAtUtc);
    private static string InformationHash(string name, string? description)
    {
        var bytes = System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(new[] { name, description });
        return Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes));
    }

    /// <summary>核对名称和说明是否与原始创建请求一致。</summary>
    /// <param name="name">目标名称。</param>
    /// <param name="description">说明。</param>
    /// <returns>名称和说明与原始创建请求一致时为 true。</returns>
    public bool MatchesCreationInformation(string name, string? description) => CreationInformationHash is null
        ? Name == name && Description == description
        : CreationInformationHash == InformationHash(name, description);

    /// <summary>更新会议名称和说明。</summary>
    /// <param name="name">目标名称。</param>
    /// <param name="description">说明。</param>
    public void UpdateInformation(string name, string? description)
    {
        var normalizedName = NormalizeName(name);
        var normalizedDescription = NormalizeDescription(description);
        CreationInformationHash ??= InformationHash(Name, Description);
        Name = normalizedName;
        Description = normalizedDescription;
    }

    /// <summary>将活动会议转入删除流程。</summary>
    public void BeginDeleting()
    {
        if (LifecycleState != MeetingLifecycleState.Active) throw new InvalidOperationException("Meeting is not active.");
        LifecycleState = MeetingLifecycleState.Deleting;
    }
    /// <summary>校验并规范化名称。</summary>
    /// <param name="value">需要规范化的名称。</param>
    /// <returns>通过校验的规范化名称。</returns>
    public static string NormalizeName(string value)
    {
        var normalized = (value ?? string.Empty).Trim().Normalize(NormalizationForm.FormC);
        if (normalized.Length is < 1 or > 128) throw new ArgumentException("Meeting name length is invalid.", nameof(value));
        return normalized;
    }
    /// <summary>校验并规范化会议说明。</summary>
    /// <param name="value">需要规范化的说明。</param>
    /// <returns>文本；没有匹配结果时为 null。</returns>
    public static string? NormalizeDescription(string? value)
    {
        if (value is null) return null;
        var normalized = value.Trim().Normalize(NormalizationForm.FormC);
        if (normalized.Length == 0) return null;
        if (normalized.Length > 2000) throw new ArgumentException("Meeting description length is invalid.", nameof(value));
        return normalized;
    }
}
