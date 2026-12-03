using Materal.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection;
using RoundTableMeeting.Abstraction.Contracts.EventBus;
using RoundTableMeeting.Abstraction.Contracts.RealtimeChat;
using RoundTableMeeting.Application.EventBus;

namespace RoundTableMeeting.Application.Tests;

public sealed class PrivateMessageHandlerTests
{
    private readonly IEventHandler<PrivateMessagePosted, MeetingDelivery<MessageDto>> _web = new PrivateMessageHandler();
    private readonly IEventHandler<PrivateMessagePosted, MeetingDelivery<SessionPrompt>> _session = new PrivateSessionMessageHandler();
    private readonly Guid _sender = Guid.NewGuid();
    private readonly Guid _recipient = Guid.NewGuid();
    private readonly Guid _mentionedThird = Guid.NewGuid();

    private MessageDto PrivateMessage() => new(
        Guid.NewGuid(), Guid.NewGuid(), 1, new(_sender, MessageAuthorKind.Agent, "甲"), "@丙 测试",
        [new(_mentionedThird, "丙", 0, 2)], DateTimeOffset.UtcNow)
    {
        Visibility = "private",
        Recipient = new(_recipient, "乙")
    };

    [Fact]
    public void WebAllowsBothPartiesAndSessionOnlyAllowsRecipientDespiteThirdPartyMention()
    {
        var evt = new PrivateMessagePosted(PrivateMessage());
        _web.Handle(evt, _sender);
        _web.Handle(evt, _recipient);
        _session.Handle(evt, _recipient);
        Assert.Throws<InvalidOperationException>(() => _session.Handle(evt, _sender));
        Assert.Throws<InvalidOperationException>(() => _session.Handle(evt, _mentionedThird));
        Assert.Throws<InvalidOperationException>(() => _web.Handle(evt, _mentionedThird));
    }

    [Fact]
    public void WebAndSessionDeliveriesHaveStableIndependentIdsAndUseTheAuthorizedSequence()
    {
        using var services = new ServiceCollection()
            .AddAutoService(typeof(MeetingEventBus).Assembly)
            .BuildServiceProvider();
        var bus = new MeetingEventBus(services);
        var recipientView = PrivateMessage();
        var senderView = recipientView with { Sequence = recipientView.Sequence + 1 };
        var recipientWeb = bus.ProjectWebMessage(_recipient, recipientView);
        var senderWeb = bus.ProjectWebMessage(_sender, senderView);
        var recipientSession = bus.ProjectSessionMessage(_recipient, recipientView);

        Assert.Equal("AppendPrivateMessage", recipientWeb.Type);
        Assert.Equal("AppendPrivateMessage", senderWeb.Type);
        Assert.Equal("SessionPromptDelivery", recipientSession.Type);
        Assert.Equal("ActionRequired", recipientSession.Payload.Purpose);
        Assert.Equal(senderView.Sequence, senderWeb.VisibleSequence);
        Assert.Equal(recipientView.Sequence, recipientSession.VisibleSequence);
        Assert.Equal(recipientView.MessageId, recipientSession.Payload.Message.MessageId);
        Assert.NotEqual(recipientWeb.EventId, senderWeb.EventId);
        Assert.NotEqual(recipientWeb.EventId, recipientSession.EventId);
        Assert.Equal(recipientWeb.EventId, bus.ProjectWebMessage(_recipient, recipientView).EventId);
        Assert.Throws<InvalidOperationException>(() => bus.ProjectWebMessage(_mentionedThird, recipientView));
        Assert.Throws<InvalidOperationException>(() => bus.ProjectSessionMessage(_mentionedThird, recipientView));
    }

    [Fact]
    public void MalformedPrivateScopeIsRejectedEvenForNamedRecipient()
    {
        var message = PrivateMessage();
        MessageDto[] malformed = [
            message with { Visibility = "public" },
            message with { Author = new(null, MessageAuthorKind.System, "系统") },
            message with { Recipient = null },
            message with { Recipient = new(_sender, "甲") }
        ];
        foreach (var item in malformed)
        {
            Assert.Throws<InvalidOperationException>(() => _web.Handle(new(item), _sender));
            Assert.Throws<InvalidOperationException>(() => _session.Handle(new(item), _recipient));
        }
    }
}
