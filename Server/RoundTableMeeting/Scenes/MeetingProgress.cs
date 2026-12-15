using RoundTableMeeting.AgentCollaboration;
using RoundTableMeeting.Scene.Sdk;

namespace RoundTableMeeting.Scenes;

/// <summary>短期展示由实际工作续期。业务完成仍以聊天投递记录为准。</summary>
/// <param name="time">用于校验展示期限的时钟。</param>
internal sealed class MeetingProgress(TimeProvider time)
{
    internal sealed record Work(Guid Room, Guid Generation, Guid Member, long Epoch, Guid? Message, Guid? TaskId,
        Guid? Peer, string? Owner, SceneAgentActivity View);

    private readonly Dictionary<Guid, Work> active = [];
    private readonly object sync = new();

    private void Sweep()
    {
        var now = time.GetUtcNow();
        foreach (var id in active.Where(x => x.Value.View.ExpiresAt <= now).Select(x => x.Key).ToArray())
            active.Remove(id);
    }

    internal Work[] Snapshot(Guid room, Guid generation)
    {
        lock (sync)
        {
            Sweep();
            return active.Values.Where(w => w.Room == room && w.Generation == generation).ToArray();
        }
    }

    internal SceneAgentActivity Processing(Guid room, Guid generation, long epoch, Guid? message, SceneAgentActivity view)
    {
        lock (sync)
        {
            Sweep();
            var next = view with { Generation = generation, ExpiresAt = time.GetUtcNow() + AgentActivityTracker.DefaultProcessingTtl };
            active[view.EventId!.Value] = new(room, generation, view.Member, epoch, message, view.EventId,
                view.Recipients?.FirstOrDefault(m => m != view.Member), null, next);
            return next;
        }
    }

    internal SceneAgentActivity Start(Guid room, Guid generation, Guid member, long epoch, Guid message, Guid? task,
        Guid? peer, string owner, string text)
    {
        lock (sync)
        {
            Sweep();
            var previous = active.Values.SingleOrDefault(w => w.Room == room && w.Generation == generation &&
                w.Member == member && w.Epoch == epoch && w.Message == message && w.TaskId == task &&
                w.Owner == owner && !w.View.Transfer);
            var id = previous?.View.ActivityId ?? Guid.NewGuid();
            var view = new SceneAgentActivity(member, task, "working", (previous?.View.Version ?? 0) + 1,
                peer.HasValue ? [member, peer.Value] : null)
            {
                ActivityId = id, Generation = generation, Text = text,
                ExpiresAt = time.GetUtcNow() + AgentActivityTracker.DefaultWorkingTtl
            };
            active[id] = new(room, generation, member, epoch, message, task, peer, owner, view);
            return view;
        }
    }

    internal Work Owned(Guid room, Guid generation, Guid member, long epoch, string owner, Guid id)
    {
        lock (sync)
        {
            Sweep();
            if (!active.TryGetValue(id, out var work) || work.Room != room || work.Generation != generation ||
                work.Member != member || work.Epoch != epoch || work.Owner != owner || work.View.Transfer)
                throw new ArgumentException("活动已结束或不可操作。");
            return work;
        }
    }

    internal SceneAgentActivity Update(Work work, string text)
    {
        lock (sync)
        {
            var id = work.View.ActivityId!.Value;
            if (active.GetValueOrDefault(id) != work || work.View.ExpiresAt <= time.GetUtcNow())
                throw new ArgumentException("活动已变更或结束。");
            var view = work.View with { Version = work.View.Version + 1, Text = text,
                ExpiresAt = time.GetUtcNow() + AgentActivityTracker.DefaultWorkingTtl };
            active[id] = work with { View = view };
            return view;
        }
    }

    internal SceneAgentActivity? BeginTransfer(Guid room, Guid generation, Guid member, Guid? message, Guid? activity)
    {
        lock (sync)
        {
            Sweep();
            // Downloads carry a verified source message. Uploads require an explicit, signed activity binding.
            var source = active.Values.FirstOrDefault(w => w.Room == room && w.Generation == generation &&
                w.Member == member && !w.View.Transfer && (message.HasValue ? w.Message == message :
                    activity.HasValue && w.View.ActivityId == activity && w.Owner != null));
            if (source == null) return null;
            var id = Guid.NewGuid();
            var view = source.View with { ActivityId = id, Transfer = true, State = "working", Version = 1,
                Text = AgentActivityTracker.DefaultAttachmentTransferText,
                ExpiresAt = time.GetUtcNow() + AgentActivityTracker.DefaultWorkingTtl };
            active[id] = source with { View = view, Owner = null };
            return view;
        }
    }

    internal SceneAgentActivity[] End(Func<Work, bool> match)
    {
        lock (sync)
        {
            Sweep();
            var ended = active.Values.Where(match).Select(w => w.View).ToArray();
            foreach (var view in ended) active.Remove(view.ActivityId!.Value);
            return ended.Select(view => view with { State = "completed", Text = null, Version = view.Version + 1 }).ToArray();
        }
    }
}
