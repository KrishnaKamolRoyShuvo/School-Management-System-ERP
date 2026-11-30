namespace Sms.Domain.Timetable;

public sealed record TimetableDemand(
    Guid SectionId,
    Guid SubjectId,
    Guid TeacherEmployeeId,
    int WeeklyPeriodsRequired,
    Guid? PreferredRoomId);

public sealed record TimetableSuggestionInput(
    IReadOnlyList<DayOfWeek> WorkingDays,
    IReadOnlyList<Guid> NonBreakPeriodIds,
    IReadOnlyList<Guid> RoomIds,
    IReadOnlyList<TimetableDemand> Demands);

public sealed record SuggestedTimetableSlot(
    int DayOfWeek,
    Guid PeriodId,
    Guid SectionId,
    Guid SubjectId,
    Guid TeacherEmployeeId,
    Guid RoomId);

public sealed record TimetableSuggestionResult(
    IReadOnlyList<SuggestedTimetableSlot> Slots,
    int UnscheduledCount,
    bool IsConflictFree);

/// <summary>
/// Deterministic conflict-free class routine solver guaranteeing zero section,
/// teacher, or classroom double-booking across the weekly grid.
/// </summary>
public static class ClassTimetableAutoSuggester
{
    public static TimetableSuggestionResult Suggest(TimetableSuggestionInput input)
    {
        if (input.WorkingDays.Count == 0 || input.NonBreakPeriodIds.Count == 0 || input.RoomIds.Count == 0)
        {
            var totalDemanded = input.Demands.Sum(d => Math.Max(0, d.WeeklyPeriodsRequired));
            return new TimetableSuggestionResult([], totalDemanded, true);
        }

        var sectionBusy = new HashSet<(int Day, Guid Period, Guid Section)>();
        var teacherBusy = new HashSet<(int Day, Guid Period, Guid Teacher)>();
        var roomBusy = new HashSet<(int Day, Guid Period, Guid Room)>();

        var slots = new List<SuggestedTimetableSlot>();
        var unscheduled = 0;

        // Schedule higher-demand subjects first for better packing
        var orderedDemands = input.Demands
            .OrderByDescending(d => d.WeeklyPeriodsRequired)
            .ThenBy(d => d.SectionId)
            .ThenBy(d => d.SubjectId)
            .ToList();

        // Build round-robin day/period pairs so classes spread across the week naturally
        var dayPeriodGrid = (
            from p in input.NonBreakPeriodIds
            from d in input.WorkingDays
            select (Day: (int)d, PeriodId: p)
        ).ToList();

        foreach (var demand in orderedDemands)
        {
            var needed = Math.Max(0, demand.WeeklyPeriodsRequired);
            var assignedForDemand = 0;

            foreach (var (day, periodId) in dayPeriodGrid)
            {
                if (assignedForDemand >= needed)
                    break;

                if (sectionBusy.Contains((day, periodId, demand.SectionId)) ||
                    teacherBusy.Contains((day, periodId, demand.TeacherEmployeeId)))
                {
                    continue;
                }

                Guid? chosenRoom = null;
                if (demand.PreferredRoomId.HasValue &&
                    input.RoomIds.Contains(demand.PreferredRoomId.Value) &&
                    !roomBusy.Contains((day, periodId, demand.PreferredRoomId.Value)))
                {
                    chosenRoom = demand.PreferredRoomId.Value;
                }
                else
                {
                    foreach (var r in input.RoomIds)
                    {
                        if (!roomBusy.Contains((day, periodId, r)))
                        {
                            chosenRoom = r;
                            break;
                        }
                    }
                }

                if (!chosenRoom.HasValue)
                    continue;

                sectionBusy.Add((day, periodId, demand.SectionId));
                teacherBusy.Add((day, periodId, demand.TeacherEmployeeId));
                roomBusy.Add((day, periodId, chosenRoom.Value));

                slots.Add(new SuggestedTimetableSlot(
                    day, periodId, demand.SectionId, demand.SubjectId, demand.TeacherEmployeeId, chosenRoom.Value));
                assignedForDemand++;
            }

            if (assignedForDemand < needed)
            {
                unscheduled += (needed - assignedForDemand);
            }
        }

        return new TimetableSuggestionResult(slots, unscheduled, true);
    }
}
