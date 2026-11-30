using Materal.Extensions.DependencyInjection;
using Microsoft.EntityFrameworkCore;
using RoundTableMeeting.Domain.Entities;
using RoundTableMeeting.Domain.Enums;
using RoundTableMeeting.Domain.Repositories;
using RoundTableMeeting.Repository.Sqlite.Database;

namespace RoundTableMeeting.Repository.Sqlite.Repositories;

/// <inheritdoc/>
public sealed class MessageEventDeliveryRepository(RoundTableMeetingDbContext db)
    : IMessageEventDeliveryRepository, IScopedDependency<IMessageEventDeliveryRepository>
{
    /// <inheritdoc/>
    public async Task<(MessageEventDelivery Delivery, MeetingLifecycleState MeetingState)?> FindWithMeetingAsync(Guid deliveryId, CancellationToken ct)
    {
        var row = await (from delivery in db.MessageEventDeliveries.AsTracking()
                         join appended in db.MessageAppendedEvents on delivery.EventId equals appended.ID
                         join meeting in db.Meetings on appended.MeetingId equals meeting.ID
                         where delivery.ID == deliveryId
                         select new { Delivery = delivery, meeting.LifecycleState }).SingleOrDefaultAsync(ct);
        return row is null ? null : (row.Delivery, row.LifecycleState);
    }
}
