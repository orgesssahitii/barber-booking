using BarberBooking.Domain.Scheduling;

namespace BarberBooking.UnitTests.Scheduling;

public class SlotCalculatorTests
{
    private const string Belgrade = "Europe/Belgrade";

    // Monday 15 June 2026: summer time, local = UTC+2.
    private static readonly DateOnly Monday = new(2026, 6, 15);

    // "Now" well before the test day, so the lead time never interferes unless a test sets it.
    private static readonly DateTime LongBefore = Utc(2026, 6, 1, 8, 0);

    // ---------- helpers ----------

    private static DateTime Utc(int y, int mo, int d, int h, int mi) => new(y, mo, d, h, mi, 0, DateTimeKind.Utc);

    private static LocalTimeRange Range(string from, string to) => new(TimeOnly.Parse(from), TimeOnly.Parse(to));

    /// <summary>A request for Monday 15 June, 09:00–17:00 open and working, 30-minute service, no buffer.</summary>
    private static SlotRequest Request(
        DateOnly? date = null,
        LocalTimeRange[]? opening = null,
        LocalTimeRange[]? working = null,
        UtcRange[]? timeOff = null,
        BookedAppointment[]? appointments = null,
        int duration = 30,
        int buffer = 0,
        int interval = 15,
        DateTime? nowUtc = null,
        int leadMinutes = 60) => new()
    {
        LocalDate = date ?? Monday,
        TimeZoneId = Belgrade,
        OpeningHours = opening ?? [Range("09:00", "17:00")],
        WorkingHours = working ?? [Range("09:00", "17:00")],
        TimeOff = timeOff ?? [],
        Appointments = appointments ?? [],
        DurationMinutes = duration,
        BufferAfterMinutes = buffer,
        SlotIntervalMinutes = interval,
        NowUtc = nowUtc ?? LongBefore,
        MinimumLeadMinutes = leadMinutes
    };

    /// <summary>Local wall-clock start times ("HH:mm") of the slots, for readable assertions.</summary>
    private static List<string> LocalTimes(IReadOnlyList<AvailableSlot> slots) =>
        slots.Select(s => s.StartLocal.ToString("HH:mm")).ToList();

    /// <summary>Monday 15 June at a local time (UTC+2) expressed as UTC.</summary>
    private static DateTime MondayLocal(int hour, int minute) => Utc(2026, 6, 15, hour - 2, minute);

    // ---------- empty days ----------

    [Fact]
    public void Shop_closed_returns_no_slots()
    {
        var slots = SlotCalculator.FindSlots(Request(opening: []));

        Assert.Empty(slots);
    }

    [Fact]
    public void Staff_not_working_returns_no_slots()
    {
        var slots = SlotCalculator.FindSlots(Request(working: []));

        Assert.Empty(slots);
    }

    [Fact]
    public void Time_off_for_the_whole_day_returns_no_slots()
    {
        var slots = SlotCalculator.FindSlots(Request(
            timeOff: [new UtcRange(Utc(2026, 6, 14, 22, 0), Utc(2026, 6, 15, 22, 0))]));

        Assert.Empty(slots);
    }

    [Fact]
    public void Past_date_returns_no_slots()
    {
        var slots = SlotCalculator.FindSlots(Request(
            date: new DateOnly(2026, 6, 14),
            nowUtc: Utc(2026, 6, 15, 8, 0)));

        Assert.Empty(slots);
    }

    // ---------- normal day ----------

    [Fact]
    public void Normal_day_gives_every_quarter_hour_that_fits()
    {
        var slots = SlotCalculator.FindSlots(Request());

        // 09:00 .. 16:30 every 15 minutes = 31 starts (16:30 + 30 min ends exactly at 17:00).
        Assert.Equal(31, slots.Count);
        Assert.Equal("09:00", LocalTimes(slots)[0]);
        Assert.Equal("09:15", LocalTimes(slots)[1]);
        Assert.Equal("16:30", LocalTimes(slots)[^1]);
    }

    [Fact]
    public void Slots_carry_both_utc_and_local_time_with_the_summer_offset()
    {
        var first = SlotCalculator.FindSlots(Request())[0];

        Assert.Equal(Utc(2026, 6, 15, 7, 0), first.StartUtc);
        Assert.Equal(DateTimeKind.Utc, first.StartUtc.Kind);
        Assert.Equal(new DateTimeOffset(2026, 6, 15, 9, 0, 0, TimeSpan.FromHours(2)), first.StartLocal);
        Assert.Equal(TimeSpan.FromHours(2), first.StartLocal.Offset);
    }

    [Fact]
    public void Slots_are_ordered_and_unique()
    {
        var slots = SlotCalculator.FindSlots(Request(
            opening: [Range("09:00", "17:00"), Range("09:00", "12:00")],     // overlapping rows
            working: [Range("09:00", "13:00"), Range("14:00", "18:00")]));

        var starts = slots.Select(s => s.StartUtc).ToList();
        Assert.Equal(starts.OrderBy(s => s).ToList(), starts);
        Assert.Equal(starts.Count, starts.Distinct().Count());
    }

    [Fact]
    public void Interval_of_30_minutes_is_respected()
    {
        var slots = SlotCalculator.FindSlots(Request(interval: 30));

        Assert.Equal(["09:00", "09:30", "10:00"], LocalTimes(slots).Take(3));
    }

    // ---------- shifts and opening hours ----------

    [Fact]
    public void Split_shift_has_no_slots_during_the_break()
    {
        var slots = SlotCalculator.FindSlots(Request(
            opening: [Range("09:00", "20:00")],
            working: [Range("09:00", "13:00"), Range("14:00", "18:00")],
            duration: 60));

        var times = LocalTimes(slots);
        Assert.Equal("09:00", times[0]);
        Assert.Contains("12:00", times);          // 12:00–13:00 just fits before the break
        Assert.DoesNotContain("12:15", times);
        Assert.DoesNotContain("13:00", times);
        Assert.DoesNotContain("13:45", times);
        Assert.Contains("14:00", times);          // first slot after the break
        Assert.Equal("17:00", times[^1]);         // 17:00–18:00 ends with the shift
    }

    [Fact]
    public void Working_hours_wider_than_opening_hours_are_clipped()
    {
        var slots = SlotCalculator.FindSlots(Request(
            opening: [Range("09:00", "17:00")],
            working: [Range("07:00", "21:00")]));

        Assert.Equal("09:00", LocalTimes(slots)[0]);
        Assert.Equal("16:30", LocalTimes(slots)[^1]);
    }

    [Fact]
    public void Service_that_does_not_fit_before_closing_is_not_offered_late()
    {
        // 60 min + 10 min buffer = 70 min; must end by 17:00, so the latest start is 15:50 -> grid 15:45.
        var slots = SlotCalculator.FindSlots(Request(duration: 60, buffer: 10));

        Assert.Equal("15:45", LocalTimes(slots)[^1]);
        Assert.DoesNotContain("16:00", LocalTimes(slots));
    }

    [Fact]
    public void Service_longer_than_the_whole_window_gives_no_slots()
    {
        var slots = SlotCalculator.FindSlots(Request(working: [Range("09:00", "10:00")], duration: 90));

        Assert.Empty(slots);
    }

    [Fact]
    public void Ninety_minute_service_near_the_end_of_a_window()
    {
        // Colouring: 90 min + 10 min buffer = 100 min.
        // Morning shift ends 13:00 -> latest start 11:20 -> grid 11:15.
        // Afternoon shift ends 18:00 -> latest start 16:20 -> grid 16:15.
        var slots = SlotCalculator.FindSlots(Request(
            opening: [Range("09:00", "20:00")],
            working: [Range("09:00", "13:00"), Range("14:00", "18:00")],
            duration: 90,
            buffer: 10));

        var times = LocalTimes(slots);
        Assert.Contains("11:15", times);
        Assert.DoesNotContain("11:30", times);
        Assert.Contains("14:00", times);
        Assert.Equal("16:15", times[^1]);
    }

    // ---------- existing appointments ----------

    [Fact]
    public void Appointment_in_the_middle_blocks_overlapping_slots()
    {
        // Existing appointment 11:00–12:00 local.
        var slots = SlotCalculator.FindSlots(Request(
            appointments: [new BookedAppointment(MondayLocal(11, 0), MondayLocal(12, 0), 0)]));

        var times = LocalTimes(slots);
        Assert.Contains("10:30", times);          // 10:30–11:00 ends exactly when the appointment starts
        Assert.DoesNotContain("10:45", times);    // would overlap 11:00–11:15
        Assert.DoesNotContain("11:00", times);
        Assert.DoesNotContain("11:30", times);
        Assert.Contains("12:00", times);          // free again right after
    }

    [Fact]
    public void Buffer_of_an_existing_appointment_blocks_the_next_slot()
    {
        // Existing 10:00–10:30 with a 15-minute buffer -> staff busy until 10:45.
        var slots = SlotCalculator.FindSlots(Request(
            appointments: [new BookedAppointment(MondayLocal(10, 0), MondayLocal(10, 30), 15)]));

        var times = LocalTimes(slots);
        Assert.Contains("09:30", times);
        Assert.DoesNotContain("10:30", times);
        Assert.Contains("10:45", times);
    }

    [Fact]
    public void Buffer_of_the_requested_service_must_fit_before_the_next_appointment()
    {
        // Next appointment at 10:00; a 30-minute service with a 15-minute buffer needs 45 minutes.
        var slots = SlotCalculator.FindSlots(Request(
            appointments: [new BookedAppointment(MondayLocal(10, 0), MondayLocal(11, 0), 0)],
            buffer: 15));

        var times = LocalTimes(slots);
        Assert.Contains("09:15", times);          // 09:15 + 45 = 10:00
        Assert.DoesNotContain("09:30", times);
    }

    [Fact]
    public void Slots_restart_right_after_an_appointment_that_ends_off_the_grid()
    {
        // Existing 09:00–09:30 + 5-minute buffer -> free from 09:35; the day stays tightly packed.
        var slots = SlotCalculator.FindSlots(Request(
            appointments: [new BookedAppointment(MondayLocal(9, 0), MondayLocal(9, 30), 5)]));

        Assert.Equal(["09:35", "09:50", "10:05"], LocalTimes(slots).Take(3));
    }

    [Fact]
    public void Overlapping_appointments_and_time_off_are_combined()
    {
        var slots = SlotCalculator.FindSlots(Request(
            appointments:
            [
                new BookedAppointment(MondayLocal(10, 0), MondayLocal(11, 0), 0),
                new BookedAppointment(MondayLocal(10, 30), MondayLocal(11, 30), 0)
            ],
            timeOff: [new UtcRange(MondayLocal(11, 15), MondayLocal(12, 0))]));

        var times = LocalTimes(slots);
        Assert.Contains("09:30", times);
        Assert.DoesNotContain("10:00", times);
        Assert.DoesNotContain("11:30", times);
        Assert.Contains("12:00", times);
    }

    [Fact]
    public void Appointment_times_from_the_database_without_utc_kind_are_treated_as_utc()
    {
        // EF Core materialises datetime2 as DateTimeKind.Unspecified.
        var start = DateTime.SpecifyKind(MondayLocal(11, 0), DateTimeKind.Unspecified);
        var end = DateTime.SpecifyKind(MondayLocal(12, 0), DateTimeKind.Unspecified);

        var slots = SlotCalculator.FindSlots(Request(appointments: [new BookedAppointment(start, end, 0)]));

        Assert.DoesNotContain("11:00", LocalTimes(slots));
        Assert.Contains("12:00", LocalTimes(slots));
    }

    // ---------- time off ----------

    [Fact]
    public void Time_off_blocks_part_of_the_day()
    {
        // Time off 13:00–15:00 local.
        var slots = SlotCalculator.FindSlots(Request(
            timeOff: [new UtcRange(MondayLocal(13, 0), MondayLocal(15, 0))]));

        var times = LocalTimes(slots);
        Assert.Contains("12:30", times);
        Assert.DoesNotContain("12:45", times);
        Assert.DoesNotContain("14:00", times);
        Assert.Contains("15:00", times);
    }

    // ---------- lead time ----------

    [Fact]
    public void Lead_time_removes_slots_that_start_too_soon()
    {
        // Now = 08:10 local; with 60 minutes lead time the earliest start is 09:10 -> first slot 09:15.
        var slots = SlotCalculator.FindSlots(Request(nowUtc: MondayLocal(8, 10)));

        Assert.Equal("09:15", LocalTimes(slots)[0]);
    }

    [Fact]
    public void Lead_time_later_in_the_day()
    {
        // Now = 14:00 local -> earliest start 15:00.
        var slots = SlotCalculator.FindSlots(Request(nowUtc: MondayLocal(14, 0)));

        Assert.Equal("15:00", LocalTimes(slots)[0]);
    }

    [Fact]
    public void Default_lead_time_is_60_minutes()
    {
        var request = new SlotRequest
        {
            LocalDate = Monday,
            TimeZoneId = Belgrade,
            OpeningHours = [Range("09:00", "17:00")],
            WorkingHours = [Range("09:00", "17:00")],
            DurationMinutes = 30,
            NowUtc = MondayLocal(9, 0)
        };

        var slots = SlotCalculator.FindSlots(request);

        Assert.Equal("10:00", LocalTimes(slots)[0]);
    }

    [Fact]
    public void After_the_last_slot_has_passed_nothing_is_left()
    {
        var slots = SlotCalculator.FindSlots(Request(nowUtc: MondayLocal(16, 0)));

        Assert.Empty(slots);
    }

    // ---------- daylight saving time ----------

    [Fact]
    public void Spring_forward_day_uses_the_summer_offset()
    {
        // Sunday 29 March 2026: clocks go 02:00 -> 03:00. 09:00 local is now UTC+2 = 07:00Z.
        var slots = SlotCalculator.FindSlots(Request(date: new DateOnly(2026, 3, 29), nowUtc: Utc(2026, 3, 1, 0, 0)));

        Assert.Equal(Utc(2026, 3, 29, 7, 0), slots[0].StartUtc);
        Assert.Equal(TimeSpan.FromHours(2), slots[0].StartLocal.Offset);
        Assert.Equal(Utc(2026, 3, 29, 14, 30), slots[^1].StartUtc);     // 16:30 local
    }

    [Fact]
    public void Day_before_spring_forward_still_uses_the_winter_offset()
    {
        var slots = SlotCalculator.FindSlots(Request(date: new DateOnly(2026, 3, 28), nowUtc: Utc(2026, 3, 1, 0, 0)));

        Assert.Equal(Utc(2026, 3, 28, 8, 0), slots[0].StartUtc);
        Assert.Equal(TimeSpan.FromHours(1), slots[0].StartLocal.Offset);
    }

    [Fact]
    public void Fall_back_day_uses_the_winter_offset()
    {
        // Sunday 25 October 2026: clocks go 03:00 -> 02:00. 09:00 local is now UTC+1 = 08:00Z.
        var slots = SlotCalculator.FindSlots(Request(date: new DateOnly(2026, 10, 25), nowUtc: Utc(2026, 10, 1, 0, 0)));

        Assert.Equal(Utc(2026, 10, 25, 8, 0), slots[0].StartUtc);
        Assert.Equal(TimeSpan.FromHours(1), slots[0].StartLocal.Offset);
        Assert.Equal(Utc(2026, 10, 25, 15, 30), slots[^1].StartUtc);    // 16:30 local
    }

    [Fact]
    public void Day_before_fall_back_still_uses_the_summer_offset()
    {
        var slots = SlotCalculator.FindSlots(Request(date: new DateOnly(2026, 10, 24), nowUtc: Utc(2026, 10, 1, 0, 0)));

        Assert.Equal(Utc(2026, 10, 24, 7, 0), slots[0].StartUtc);
        Assert.Equal(TimeSpan.FromHours(2), slots[0].StartLocal.Offset);
    }

    [Fact]
    public void Window_across_the_spring_forward_gap_has_one_hour_less()
    {
        // Open 01:00–05:00 local on 29 March: 01:00 CET = 00:00Z, 05:00 CEST = 03:00Z -> only 3 real hours.
        var slots = SlotCalculator.FindSlots(Request(
            date: new DateOnly(2026, 3, 29),
            opening: [Range("01:00", "05:00")],
            working: [Range("01:00", "05:00")],
            duration: 60,
            nowUtc: Utc(2026, 3, 1, 0, 0)));

        // 60-minute slots starting 00:00Z .. 02:00Z every 15 minutes = 9 starts.
        Assert.Equal(9, slots.Count);
        Assert.Equal(Utc(2026, 3, 29, 0, 0), slots[0].StartUtc);
        Assert.Equal(Utc(2026, 3, 29, 2, 0), slots[^1].StartUtc);
        // 02:xx local does not exist that night: 01:45 is followed by 03:00.
        Assert.DoesNotContain(slots, s => s.StartLocal.Hour == 2);
        Assert.Equal(["01:45", "03:00"], LocalTimes(slots).Skip(3).Take(2));
    }

    [Fact]
    public void Window_across_the_fall_back_overlap_has_one_hour_more()
    {
        // Open 01:00–04:00 local on 25 October: 01:00 CEST = 23:00Z (24th), 04:00 CET = 03:00Z -> 4 real hours.
        var slots = SlotCalculator.FindSlots(Request(
            date: new DateOnly(2026, 10, 25),
            opening: [Range("01:00", "04:00")],
            working: [Range("01:00", "04:00")],
            duration: 60,
            nowUtc: Utc(2026, 10, 1, 0, 0)));

        // 60-minute slots starting 23:00Z .. 02:00Z every 15 minutes = 13 starts, all distinct instants.
        Assert.Equal(13, slots.Count);
        Assert.Equal(Utc(2026, 10, 24, 23, 0), slots[0].StartUtc);
        Assert.Equal(Utc(2026, 10, 25, 2, 0), slots[^1].StartUtc);
        // 02:00 local happens twice, once at +02:00 and once at +01:00.
        var twoOClock = slots.Where(s => s.StartLocal.ToString("HH:mm") == "02:00").ToList();
        Assert.Equal(2, twoOClock.Count);
        Assert.Equal([TimeSpan.FromHours(2), TimeSpan.FromHours(1)], twoOClock.Select(s => s.StartLocal.Offset));
    }

    [Fact]
    public void Window_starting_inside_the_spring_forward_gap_starts_at_the_first_real_instant()
    {
        // 02:30 does not exist on 29 March; it is read as 03:30 CEST (01:30Z).
        var slots = SlotCalculator.FindSlots(Request(
            date: new DateOnly(2026, 3, 29),
            opening: [Range("02:30", "06:00")],
            working: [Range("02:30", "06:00")],
            nowUtc: Utc(2026, 3, 1, 0, 0)));

        Assert.Equal(Utc(2026, 3, 29, 1, 30), slots[0].StartUtc);
        Assert.Equal("03:30", LocalTimes(slots)[0]);
    }

    // ---------- input validation ----------

    [Theory]
    [InlineData(0, 0, 15, 60)]
    [InlineData(-5, 0, 15, 60)]
    [InlineData(30, -1, 15, 60)]
    [InlineData(30, 0, 0, 60)]
    [InlineData(30, 0, 15, -1)]
    public void Invalid_numbers_are_rejected(int duration, int buffer, int interval, int lead)
    {
        var request = Request(duration: duration, buffer: buffer, interval: interval, leadMinutes: lead);

        Assert.Throws<ArgumentOutOfRangeException>(() => SlotCalculator.FindSlots(request));
    }

    [Fact]
    public void Unknown_time_zone_is_rejected()
    {
        var request = Request() with { TimeZoneId = "Mars/Olympus" };

        Assert.Throws<TimeZoneNotFoundException>(() => SlotCalculator.FindSlots(request));
    }
}
