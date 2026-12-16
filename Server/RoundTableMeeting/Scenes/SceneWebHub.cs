using Microsoft.AspNetCore.SignalR;
using RoundTableMeeting.RealtimeChat;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using RoundTableMeeting.Authentication;
using RoundTableMeeting.Domain.Entities;
using RoundTableMeeting.Domain.Enums;
using RoundTableMeeting.Repository.Sqlite.Database;
using RoundTableMeeting.Scene.Sdk;

namespace RoundTableMeeting.Scenes;

/// <summary>将场景页面的连接绑定到已认证账号和该页面的房间、代次。</summary>
internal sealed class SceneWebHub : Hub
{
    /// <inheritdoc/>
    public override async Task OnConnectedAsync()
    {
        var query = Context.GetHttpContext()?.Request.Query;
        if (query is null || !Guid.TryParse(query["room"], out var room)
            || !Guid.TryParse(query["generation"], out var generation)
            || !Guid.TryParse(Context.User?.FindFirst(AuthenticationConstants.ClaimType)?.Value, out var user))
        {
            Context.Abort();
            return;
        }
        await Groups.AddToGroupAsync(Context.ConnectionId, Group(room, generation, user));
        await base.OnConnectedAsync();
        await Clients.Caller.SendAsync("sceneReady");
    }

    internal static string Group(Guid room, Guid generation, Guid user) => $"{room:D}/{generation:D}/{user:D}";

    internal static async Task DeliverAsync(RoundTableMeetingDbContext db, IHubContext<SceneWebHub> hub,
        IHubContext<RoomDirectoryHub> directory, string extensionId, SceneWebEvent message, CancellationToken ct,
        bool requireCurrentScene = false)
    {
        using var tx = await db.Database.BeginTransactionAsync(ct);
        if (message.Name == SceneMemberTask.EventName)
        {
            if (requireCurrentScene && !await db.Set<RoomScene>().AnyAsync(s => s.MeetingId == message.Room &&
                s.Generation == message.Generation && s.ExtensionId == extensionId, ct)) return;
            if (message.Recipients is not { Count: 1 } || message.Payload.ValueKind != JsonValueKind.Object ||
                !message.Payload.TryGetProperty("taskId", out var id) || id.ValueKind != JsonValueKind.String ||
                !id.TryGetGuid(out var taskId) || taskId == Guid.Empty ||
                !message.Payload.TryGetProperty("completed", out var status) ||
                status.ValueKind is not (JsonValueKind.True or JsonValueKind.False)) return;
            var recipient = message.Recipients[0];
            var member = await db.MeetingParticipants.SingleOrDefaultAsync(m => m.ID == recipient && m.MeetingId == message.Room &&
                m.MembershipState == MeetingMembershipState.Joined && db.Meetings.Any(r =>
                    r.ID == m.MeetingId && r.LifecycleState == MeetingLifecycleState.Active), ct);
            if (member == null) return;
            var entry = await db.Set<RoomMemberTask>().AsTracking().SingleOrDefaultAsync(t => t.MeetingId == message.Room &&
                t.ExtensionId == extensionId && t.ParticipantId == recipient && t.TaskId == taskId, ct);
            if (entry == null) db.Add(new RoomMemberTask { MeetingId = message.Room, ParticipantId = recipient,
                ExtensionId = extensionId, TaskId = taskId, Completed = status.GetBoolean() });
            else if (status.GetBoolean()) entry.Completed = true;
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
            if (member.UserId is Guid userId)
                await directory.Clients.Group(RoomDirectoryHub.AccountGroup(userId)).SendAsync("memberTasksChanged", message.Room, ct);
            return;
        }
        var members = db.MeetingParticipants.Where(m => m.MeetingId == message.Room && m.UserId.HasValue
            && m.ParticipantType == ParticipantType.Human && m.MembershipState == MeetingMembershipState.Joined
            && db.Set<RoomScene>().Any(s => s.MeetingId == m.MeetingId && s.Generation == message.Generation && s.ExtensionId == extensionId)
            && db.Meetings.Any(r => r.ID == m.MeetingId && r.LifecycleState == MeetingLifecycleState.Active));
        if (message.Recipients is { } recipients)
        {
            var ids = recipients.ToArray();
            members = members.Where(m => ids.Contains(m.ID));
        }
        var users = await members.Select(m => m.UserId!.Value).Distinct().ToArrayAsync(ct);
        if (message.Name == SceneReminder.EventName)
        {
            if (message.Recipients is { Count: > 0 } && users.Length > 0)
                await directory.Clients.Groups(users.Select(RoomDirectoryHub.AccountGroup).ToArray()).SendAsync(
                    "sceneReminder", new { message.Id, message.Room, extensionId, message.Payload }, ct);
        }
        else if (message.Name == SceneDesktopNotification.EventName)
        {
            if (message.Recipients is { Count: > 0 } && users.Length > 0 &&
                message.Payload.ValueKind == JsonValueKind.Object &&
                message.Payload.TryGetProperty("title", out var title) && title.ValueKind == JsonValueKind.String &&
                message.Payload.TryGetProperty("body", out var body) && body.ValueKind == JsonValueKind.String)
            {
                await directory.Clients.Groups(users.Select(RoomDirectoryHub.AccountGroup).ToArray()).SendAsync(
                    "desktopNotification", new { message.Id, message.Room, extensionId, title, body }, ct);
            }
        }
        else if (users.Length > 0)
        {
            var groups = users.Select(user => Group(message.Room, message.Generation, user)).ToArray();
            await hub.Clients.Groups(groups).SendAsync("sceneEvent", new { message.Id, message.Name, message.Payload }, ct);
        }
        await tx.CommitAsync(ct);
    }
}
