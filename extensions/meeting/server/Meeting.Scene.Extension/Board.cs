using RoundTableMeeting.Scene.Sdk;

namespace Meeting.Scene.Extension;

internal sealed record BoardNote(Guid Author, string Kind, string Text, DateTimeOffset At);
internal sealed record Topic(Guid Id, string Title, Guid MessageId, string Author, string Quote)
{
    public long Revision { get; set; } = 1;
    public List<BoardNote> Notes { get; init; } = [];
    public string Decision { get; set; } = "";
    public Guid? ConfirmedBy { get; set; }
}
internal sealed record WorkItem(Guid Id, Guid TopicId, string Title, string Criteria, Guid[] Dependencies)
{
    public long Revision { get; set; } = 1;
    public string State { get; set; } = "open";
    public Guid? Owner { get; set; }
    public List<BoardNote> Notes { get; init; } = [];
}
internal sealed record BoardResult(bool Accepted, object Item);

internal sealed class Board
{
    public List<Topic> Topics { get; init; } = [];
    public List<WorkItem> Tasks { get; init; } = [];

    public BoardResult Apply(SceneContext context, BoardRequest request)
    {
        string Required(string? value) => !string.IsNullOrWhiteSpace(value) ? value.Trim() :
            throw new ArgumentException("请填写内容和必要的验收条件。");
        string Text() => Required(request.Text);
        BoardNote Note(string value) => new(context.Actor, request.Kind, value, DateTimeOffset.UtcNow);
        void Creator()
        {
            if (!context.IsCreator) throw new ArgumentException("仅会议创建者可以执行此操作。");
        }
        if (request.Kind == "excerpt")
        {
            var messageId = request.MessageId!.Value;
            var source = context.ReadPublicMessage(messageId) ?? throw new ArgumentException("找不到可摘录的公屏消息。");
            var topic = new Topic(Guid.NewGuid(), Text(), messageId, source.Author, source.Content);
            topic.Notes.Add(Note(topic.Title));
            Topics.Add(topic);
            return new(true, topic);
        }
        if (request.Kind is "comment" or "object" or "draft" or "confirm" or "task")
        {
            var topic = Topics.SingleOrDefault(t => t.Id == request.Id) ?? throw new ArgumentException("议题不存在。");
            if (topic.Revision != request.ExpectedRevision) return new(false, topic);
            switch (request.Kind)
            {
                case "comment":
                case "object":
                    topic.Notes.Add(Note(Text()));
                    break;
                case "draft":
                    if (topic.ConfirmedBy != null) throw new ArgumentException("已确认的决议不能修改。");
                    topic.Decision = Text();
                    topic.Notes.Add(Note(topic.Decision));
                    break;
                case "confirm":
                    Creator();
                    if (topic.ConfirmedBy != null || topic.Decision == "") throw new ArgumentException("没有待确认的草案。");
                    topic.ConfirmedBy = context.Actor;
                    topic.Notes.Add(Note(topic.Decision));
                    break;
                case "task":
                    if (topic.ConfirmedBy == null) throw new ArgumentException("请先确认决议。");
                    var dependencies = request.Dependencies?.Distinct().ToArray() ?? [];
                    if (dependencies.Any(id => !Tasks.Any(t => t.Id == id))) throw new ArgumentException("前置任务不存在。");
                    var task = new WorkItem(Guid.NewGuid(), topic.Id, Text(), Required(request.Criteria), dependencies);
                    task.Notes.Add(Note(task.Title));
                    Tasks.Add(task);
                    topic.Revision++;
                    return new(true, task);
            }
            topic.Revision++;
            return new(true, topic);
        }

        var work = Tasks.SingleOrDefault(t => t.Id == request.Id) ?? throw new ArgumentException("任务不存在。");
        if (work.Revision != request.ExpectedRevision) return new(false, work);
        var owner = work.Owner == context.Actor;
        string note;
        switch (request.Kind)
        {
            case "claim" when work.State == "open":
            case "assign" when work.State != "done":
                if (request.Kind == "assign") Creator();
                if (work.Dependencies.Any(id => Tasks.Single(t => t.Id == id).State != "done"))
                    throw new ArgumentException("前置任务尚未完成。");
                var id = request.Kind == "claim" ? context.Actor : request.Assignee;
                var person = context.GetMembers().SingleOrDefault(m =>
                    m.ParticipantId == id && m.MembershipState == SceneMembershipState.Joined)
                    ?? throw new ArgumentException("请选择在会成员。");
                work.Owner = person.ParticipantId;
                work.State = "active";
                note = person.DisplayName;
                break;
            case "progress" when owner && work.State == "active":
                note = Text();
                break;
            case "block" when owner && work.State == "active":
                note = Text();
                work.State = "blocked";
                break;
            case "resume" when owner && work.State == "blocked":
                note = "恢复进行";
                work.State = "active";
                break;
            case "submit" when owner && work.State == "active":
                note = Text();
                work.State = "review";
                break;
            case "accept" when work.State == "review":
                Creator();
                note = "验收通过";
                work.State = "done";
                break;
            case "return" when work.State == "review":
                Creator();
                note = Text();
                work.State = "active";
                break;
            default: throw new ArgumentException("当前身份或任务状态不允许此操作。");
        }
        work.Revision++;
        work.Notes.Add(Note(note));
        return new(true, work);
    }
}
