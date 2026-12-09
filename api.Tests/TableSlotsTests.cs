using Longere.Api.Tests.Fakes;

namespace Longere.Api.Tests;

public class TableSlotsTests
{
    private readonly TestApp app = new();

    [Fact]
    public void Slots_follow_the_weekly_hours()
    {
        // Thursday 10 Dec 2026: lunch 12:00–13:30 and dinner 19:00–20:30, every 30 minutes.
        var slots = app.Slots.All(new DateOnly(2026, 12, 10)).Select(s => s.Label);
        Assert.Equal(["12:00", "12:30", "13:00", "13:30", "19:00", "19:30", "20:00", "20:30"], slots);
    }

    [Fact]
    public void Weekly_closing_day_and_exceptional_closure_have_no_slot()
    {
        Assert.Empty(app.Slots.All(new DateOnly(2026, 12, 14))); // Monday
        Assert.Empty(app.Slots.All(new DateOnly(2026, 12, 25))); // fermeture "Noël" (A5)
        Assert.Equal("Noël", app.Slots.Closure(new DateOnly(2026, 12, 25))?.MotifFr);
    }

    [Fact]
    public void Past_slots_of_today_are_not_bookable()
    {
        app.SetParis(2026, 12, 8, 13, 10);
        var labels = app.Slots.Bookable(new DateOnly(2026, 12, 8)).Select(s => s.Label);
        Assert.Equal(["13:30", "19:00", "19:30", "20:00", "20:30"], labels);
    }

    [Fact]
    public void Nothing_is_bookable_after_the_last_service_of_today()
    {
        app.SetParis(2026, 12, 8, 21, 0);
        Assert.Empty(app.Slots.Bookable(new DateOnly(2026, 12, 8)));
    }

    [Fact]
    public void Past_days_and_days_beyond_the_window_are_not_bookable()
    {
        Assert.Empty(app.Slots.Bookable(new DateOnly(2026, 12, 4)));
        Assert.Empty(app.Slots.Bookable(new DateOnly(2027, 3, 1)));
    }
}
