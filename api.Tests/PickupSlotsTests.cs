using Longere.Api.Services;
using Longere.Api.Services.Paniers;
using Longere.Api.Tests.Fakes;

namespace Longere.Api.Tests;

public sealed class PickupSlotsTests
{
    [Fact]
    public void Pickup_days_have_slots_of_the_configured_length()
    {
        var app = new TestApp();
        var friday = app.Pickup.All(new DateOnly(2026, 12, 11));
        Assert.Equal(["17:00", "17:30", "18:00", "18:30"], friday.Select(s => s.Label));
        Assert.Equal(new TimeOnly(19, 0), friday[^1].Fin);
    }

    [Fact]
    public void Other_days_and_closures_have_no_slot()
    {
        var app = new TestApp();
        Assert.Empty(app.Pickup.All(new DateOnly(2026, 12, 10))); // Thursday
        Assert.Empty(app.Pickup.All(new DateOnly(2026, 12, 25))); // Christmas, a Friday, closed
    }

    [Fact]
    public void Upcoming_drops_started_slots_of_today()
    {
        var app = new TestApp();
        app.SetParis(2026, 12, 11, 17, 45);
        var first = app.Pickup.Upcoming()[0];
        Assert.Equal(new DateOnly(2026, 12, 11), first.Date);
        Assert.Equal(["18:00", "18:30"], first.Slots.Select(s => s.Label));
    }

    [Fact]
    public void Deadline_is_the_slot_start_minus_the_notice_in_paris_time()
    {
        var slot = new PickupSlot(new DateOnly(2026, 12, 11), new TimeOnly(17, 0), new TimeOnly(17, 30));
        // Friday 17:00 minus 23 h = Thursday 18:00 in Paris = 17:00 UTC in winter.
        Assert.Equal(new DateTimeOffset(2026, 12, 10, 17, 0, 0, TimeSpan.Zero), PickupSlots.Deadline(slot, 23));
    }

    [Fact]
    public void Deadline_across_the_spring_dst_change_counts_real_hours()
    {
        // Sunday 28 Mar 2027 starts summer time at 02:00. Saturday 27 Mar 17:00 (UTC+1) → 16:00 UTC; Monday 29 17:00 (UTC+2) → 15:00 UTC.
        var monday = new PickupSlot(new DateOnly(2027, 3, 29), new TimeOnly(17, 0), new TimeOnly(17, 30));
        Assert.Equal(new DateTimeOffset(2027, 3, 27, 15, 0, 0, TimeSpan.Zero), PickupSlots.Deadline(monday, 48));
        Assert.Equal(16, ParisTime.ToParis(PickupSlots.Deadline(monday, 48)).Hour);
    }
}
