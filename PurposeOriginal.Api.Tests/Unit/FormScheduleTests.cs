using PurposeOriginal.Api.Domain.Ofe.Events;
using PurposeOriginal.Api.Features.Ofe.Events;

namespace PurposeOriginal.Api.Tests.Unit;

public class FormScheduleTests
{
    private static readonly DateTime EventEnds = new(2027, 12, 1, 21, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime Opens = new(2027, 3, 1, 0, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime Closes = new(2027, 4, 1, 0, 0, 0, DateTimeKind.Utc);

    private static DateTime At(int month, int day) => new(2027, month, day, 12, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void No_open_date_is_coming_soon() =>
        Assert.Equal(FormState.ComingSoon, FormSchedule.GetState(null, null, EventEnds, At(1, 1)));

    [Fact]
    public void Before_the_open_date_is_opens_soon() =>
        Assert.Equal(FormState.OpensSoon, FormSchedule.GetState(Opens, Closes, EventEnds, At(2, 1)));

    [Fact]
    public void Between_the_dates_is_open() =>
        Assert.Equal(FormState.Open, FormSchedule.GetState(Opens, Closes, EventEnds, At(3, 15)));

    [Fact]
    public void Open_exactly_at_the_open_date() =>
        Assert.Equal(FormState.Open, FormSchedule.GetState(Opens, Closes, EventEnds, Opens));

    [Fact]
    public void Closed_exactly_at_the_close_date() =>
        Assert.Equal(FormState.Closed, FormSchedule.GetState(Opens, Closes, EventEnds, Closes));

    [Fact]
    public void No_close_date_stays_open_until_the_event_ends()
    {
        Assert.Equal(FormState.Open, FormSchedule.GetState(Opens, null, EventEnds, At(11, 30)));
        Assert.Equal(FormState.Closed, FormSchedule.GetState(Opens, null, EventEnds, EventEnds));
    }

    [Fact]
    public void After_the_event_ends_is_closed_even_without_dates() =>
        Assert.Equal(FormState.Closed, FormSchedule.GetState(null, null, EventEnds, EventEnds.AddDays(1)));

    [Fact]
    public void Sold_out_only_while_open()
    {
        Assert.Equal(FormState.SoldOut, FormSchedule.GetState(Opens, Closes, EventEnds, At(3, 15), soldOut: true));
        Assert.Equal(FormState.OpensSoon, FormSchedule.GetState(Opens, Closes, EventEnds, At(2, 1), soldOut: true));
        Assert.Equal(FormState.Closed, FormSchedule.GetState(Opens, Closes, EventEnds, At(5, 1), soldOut: true));
    }
}
