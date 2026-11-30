using FsCheck;
using FsCheck.Fluent;
using FsCheck.Xunit;
using Sms.Domain.Timetable;

namespace Sms.UnitTests;

public sealed class TimetableDomainTests
{
    [Property(MaxTest = 100)]
    public Property Property_ClassTimetableAutoSuggester_NeverCreatesSectionTeacherOrRoomClashes()
    {
        var gen = from demandCount in Gen.Choose(2, 12)
                  from periodCount in Gen.Choose(2, 6)
                  from roomCount in Gen.Choose(1, 4)
                  select (demandCount, periodCount, roomCount);

        return Prop.ForAll(gen.ToArbitrary(), sample =>
        {
            var workingDays = new[] { DayOfWeek.Sunday, DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday };
            var periods = Enumerable.Range(0, sample.periodCount).Select(_ => Guid.CreateVersion7()).ToList();
            var rooms = Enumerable.Range(0, sample.roomCount).Select(_ => Guid.CreateVersion7()).ToList();
            var sections = Enumerable.Range(0, 3).Select(_ => Guid.CreateVersion7()).ToList();
            var teachers = Enumerable.Range(0, 4).Select(_ => Guid.CreateVersion7()).ToList();

            var demands = Enumerable.Range(0, sample.demandCount).Select(i => new TimetableDemand(
                sections[i % sections.Count],
                Guid.CreateVersion7(),
                teachers[i % teachers.Count],
                (i % 3) + 1,
                rooms[i % rooms.Count])).ToList();

            var result = ClassTimetableAutoSuggester.Suggest(new TimetableSuggestionInput(
                workingDays, periods, rooms, demands));

            var sectionSlots = result.Slots.Select(s => (s.DayOfWeek, s.PeriodId, s.SectionId)).ToList();
            var teacherSlots = result.Slots.Select(s => (s.DayOfWeek, s.PeriodId, s.TeacherEmployeeId)).ToList();
            var roomSlots = result.Slots.Select(s => (s.DayOfWeek, s.PeriodId, s.RoomId)).ToList();

            var noSectionClash = sectionSlots.Count == sectionSlots.Distinct().Count();
            var noTeacherClash = teacherSlots.Count == teacherSlots.Distinct().Count();
            var noRoomClash = roomSlots.Count == roomSlots.Distinct().Count();

            return result.IsConflictFree && noSectionClash && noTeacherClash && noRoomClash;
        });
    }
}
