using Microsoft.EntityFrameworkCore;
using Npgsql;
using Sms.Application.Common.Exceptions;
using Sms.Application.Foundation;
using Sms.Application.Security;
using Sms.Contracts.Foundation;
using Sms.Infrastructure.Persistence;

namespace Sms.Infrastructure.Foundation;

public sealed class DevSampleDataSeeder(
    SmsDbContext dbContext,
    ICurrentUserContext currentUser) : IDevSampleDataSeeder
{
    public async Task<DevSeedResultDto> SeedSampleDataAsync(CancellationToken ct = default)
    {
        await using var conn = new NpgsqlConnection(dbContext.Database.GetConnectionString());
        await conn.OpenAsync(ct);

        await using (var chk = new NpgsqlCommand(
            "SELECT COUNT(*)::int FROM academics.academic_sessions WHERE institution_id = @inst;", conn))
        {
            chk.Parameters.AddWithValue("inst", currentUser.InstitutionId);
            var existingSessions = (int)(await chk.ExecuteScalarAsync(ct))!;
            if (existingSessions > 0)
            {
                await using var cntCmd = new NpgsqlCommand("""
                    SELECT
                        (SELECT COUNT(*)::int FROM people.students WHERE institution_id = @inst),
                        (SELECT COUNT(*)::int FROM academics.sections WHERE institution_id = @inst),
                        (SELECT COUNT(*)::int FROM finance.student_fee_schedules WHERE institution_id = @inst),
                        (SELECT COUNT(*)::int FROM comms.notices WHERE institution_id = @inst);
                    """, conn);
                cntCmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
                await using var r = await cntCmd.ExecuteReaderAsync(ct);
                await r.ReadAsync(ct);
                return new DevSeedResultDto(true, r.GetInt32(0), r.GetInt32(1), r.GetInt32(2), r.GetInt32(3));
            }
        }

        Guid branchId, wingId;
        string branchCode;
        await using (var bCmd = new NpgsqlCommand(
            "SELECT id, branch_code FROM core.branches WHERE institution_id = @inst ORDER BY created_at ASC LIMIT 1;", conn))
        {
            bCmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
            await using var r = await bCmd.ExecuteReaderAsync(ct);
            if (!await r.ReadAsync(ct))
                throw new DomainRuleException("NO_BRANCH", "No branch found for institution.");
            branchId = r.GetGuid(0);
            branchCode = r.GetString(1);
        }

        await using (var wCmd = new NpgsqlCommand(
            "SELECT id FROM core.academic_wings WHERE institution_id = @inst LIMIT 1;", conn))
        {
            wCmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
            wingId = (Guid)(await wCmd.ExecuteScalarAsync(ct))!;
        }

        await using var tx = await conn.BeginTransactionAsync(ct);

        var sessionId = Guid.CreateVersion7();
        var class9Id = Guid.CreateVersion7();
        var class10Id = Guid.CreateVersion7();
        var shiftId = Guid.CreateVersion7();
        var secAId = Guid.CreateVersion7();
        var secBId = Guid.CreateVersion7();
        var groupId = Guid.CreateVersion7();
        var attSessionId = Guid.CreateVersion7();
        var cycleId = Guid.CreateVersion7();
        var nodeId = Guid.CreateVersion7();

        await using (var acadCmd = new NpgsqlCommand("""
            INSERT INTO academics.academic_sessions (id, institution_id, wing_id, code, name_en, name_bn, start_date, end_date, is_active, is_closed)
            VALUES (@sessId, @inst, @wing, '2026', 'Academic Year 2026', 'শিক্ষাবর্ষ ২০২৬', '2026-01-01', '2026-12-31', TRUE, FALSE);

            INSERT INTO academics.academic_classes (id, institution_id, code, name_en, name_bn, sort_order)
            VALUES
                (@cls9, @inst, 'CLS09', 'Class 9', 'নবম শ্রেণি', 9),
                (@cls10, @inst, 'CLS10', 'Class 10', 'দশম শ্রেণি', 10);

            INSERT INTO academics.shifts (id, institution_id, branch_id, code, name_en, name_bn, start_time, end_time)
            VALUES (@shiftId, @inst, @branch, 'MORN', 'Morning Shift', 'প্রভাতি শাখা', '08:00', '13:00');

            INSERT INTO academics.sections (id, institution_id, branch_id, wing_id, academic_session_id, class_id, shift_id, name, capacity)
            VALUES
                (@secA, @inst, @branch, @wing, @sessId, @cls9, @shiftId, 'Section A', 40),
                (@secB, @inst, @branch, @wing, @sessId, @cls10, @shiftId, 'Section B', 40);

            INSERT INTO academics.subject_groups (id, institution_id, code, name_en, name_bn)
            VALUES (@grpId, @inst, 'SCI', 'Science', 'বিজ্ঞান');

            INSERT INTO academics.subjects (id, institution_id, code, name_en, name_bn, paper_type, evaluation_mode)
            VALUES
                (gen_random_uuid(), @inst, 'BAN101', 'Bangla', 'বাংলা', 'SinglePaper', 'NumericMarks'),
                (gen_random_uuid(), @inst, 'ENG101', 'English', 'ইংরেজি', 'SinglePaper', 'NumericMarks'),
                (gen_random_uuid(), @inst, 'MAT101', 'Mathematics', 'গণিত', 'SinglePaper', 'NumericMarks'),
                (gen_random_uuid(), @inst, 'PHY101', 'Physics', 'পদার্থবিজ্ঞান', 'SinglePaper', 'NumericMarks');

            INSERT INTO admission.admission_cycles (
                id, institution_id, branch_id, wing_id, academic_session_id, class_id, section_id,
                code, name_en, name_bn, opens_at, closes_at, seat_capacity, seat_hold_ttl_minutes,
                min_passing_score, gender_policy, status
            ) VALUES (
                @cycleId, @inst, @branch, @wing, @sessId, @cls9, @secA,
                'ADM-2026-CLS09', 'Class 9 Admission 2026', 'নবম শ্রেণি ভর্তি ২০২৬',
                NOW() - INTERVAL '1 day', NOW() + INTERVAL '90 days', 30, 60, 40.00, 'CoEducation', 'Open'
            );

            INSERT INTO attendance.student_attendance_sessions (
                id, institution_id, branch_id, academic_session_id, section_id, attendance_date, mode, taken_by_user_id, origin_node_id
            ) VALUES (
                @attSessId, @inst, @branch, @sessId, @secA, CURRENT_DATE, 'Daily', @actor, @nodeId
            );
            """, conn, tx))
        {
            acadCmd.Parameters.AddWithValue("sessId", sessionId);
            acadCmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
            acadCmd.Parameters.AddWithValue("wing", wingId);
            acadCmd.Parameters.AddWithValue("cls9", class9Id);
            acadCmd.Parameters.AddWithValue("cls10", class10Id);
            acadCmd.Parameters.AddWithValue("shiftId", shiftId);
            acadCmd.Parameters.AddWithValue("branch", branchId);
            acadCmd.Parameters.AddWithValue("secA", secAId);
            acadCmd.Parameters.AddWithValue("secB", secBId);
            acadCmd.Parameters.AddWithValue("grpId", groupId);
            acadCmd.Parameters.AddWithValue("cycleId", cycleId);
            acadCmd.Parameters.AddWithValue("attSessId", attSessionId);
            acadCmd.Parameters.AddWithValue("actor", currentUser.UserId);
            acadCmd.Parameters.AddWithValue("nodeId", nodeId);
            await acadCmd.ExecuteNonQueryAsync(ct);
        }

        (string NameEn, string NameBn, string Gender, string Blood, string Phone, decimal Paid)[] sampleStudents =
        [
            ("Nadia Rahman", "নাদিয়া রহমান", "Female", "A+", "+8801711100001", 4500m),
            ("Tanvir Ahmed", "তানভীর আহমেদ", "Male", "B+", "+8801711100002", 4500m),
            ("Farhana Akter", "ফারহানা আক্তার", "Female", "O+", "+8801711100003", 4500m),
            ("Rafiqul Islam", "রফিকুল ইসলাম", "Male", "AB+", "+8801711100004", 4500m),
            ("Samira Chowdhury", "সামিরা চৌধুরী", "Female", "A+", "+8801711100005", 3000m),
            ("Mahmudul Hasan", "মাহমুদুল হাসান", "Male", "O+", "+8801711100006", 3000m),
        ];

        for (var i = 0; i < sampleStudents.Length; i++)
        {
            var s = sampleStudents[i];
            var personId = Guid.CreateVersion7();
            var studentId = Guid.CreateVersion7();
            var enrollmentId = Guid.CreateVersion7();
            var secId = i < 3 ? secAId : secBId;
            var clsId = i < 3 ? class9Id : class10Id;
            var attStatus = i == 5 ? "Late" : "Present";
            var feeStatus = s.Paid >= 4500m ? "PAID" : "PARTIALLY_PAID";

            await using var stuCmd = new NpgsqlCommand("""
                INSERT INTO people.persons (id, institution_id, name_en, name_bn, date_of_birth, gender, blood_group, address_en, address_bn, phone_e164)
                VALUES (@pid, @inst, @nen, @nbn, '2011-04-15', @gen, @bg, 'Dhaka', 'ঢাকা', @phone);

                INSERT INTO people.students (id, institution_id, branch_id, wing_id, person_id, student_code, status, origin_node_id)
                VALUES (@sid, @inst, @branch, @wing, @pid, @scode, 'Active', @nodeId);

                INSERT INTO academics.enrollments (id, institution_id, branch_id, wing_id, student_id, academic_session_id, class_id, section_id, subject_group_id, roll_number, status, origin_node_id)
                VALUES (@eid, @inst, @branch, @wing, @sid, @sessId, @clsId, @secId, @grpId, @roll, 'Active', @nodeId);

                INSERT INTO attendance.student_attendance_records (id, session_id, institution_id, branch_id, student_id, status, original_status)
                VALUES (gen_random_uuid(), @attSessId, @inst, @branch, @sid, @attStatus, @attStatus);

                INSERT INTO finance.student_fee_schedules (id, institution_id, branch_id, enrollment_id, cohort_code, fee_type, billing_year_month, net_amount, paid_amount, status)
                VALUES (gen_random_uuid(), @inst, @branch, @eid, 'COH-2026', 'MONTHLY_TUITION', '2026-03', 4500.00, @paid, @feeStatus);
                """, conn, tx);
            stuCmd.Parameters.AddWithValue("pid", personId);
            stuCmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
            stuCmd.Parameters.AddWithValue("nen", s.NameEn);
            stuCmd.Parameters.AddWithValue("nbn", s.NameBn);
            stuCmd.Parameters.AddWithValue("gen", s.Gender);
            stuCmd.Parameters.AddWithValue("bg", s.Blood);
            stuCmd.Parameters.AddWithValue("phone", s.Phone);
            stuCmd.Parameters.AddWithValue("sid", studentId);
            stuCmd.Parameters.AddWithValue("branch", branchId);
            stuCmd.Parameters.AddWithValue("wing", wingId);
            stuCmd.Parameters.AddWithValue("scode", $"{branchCode}-2026-{i + 1:D4}");
            stuCmd.Parameters.AddWithValue("nodeId", nodeId);
            stuCmd.Parameters.AddWithValue("eid", enrollmentId);
            stuCmd.Parameters.AddWithValue("sessId", sessionId);
            stuCmd.Parameters.AddWithValue("clsId", clsId);
            stuCmd.Parameters.AddWithValue("secId", secId);
            stuCmd.Parameters.AddWithValue("grpId", groupId);
            stuCmd.Parameters.AddWithValue("roll", i + 1);
            stuCmd.Parameters.AddWithValue("attSessId", attSessionId);
            stuCmd.Parameters.AddWithValue("attStatus", attStatus);
            stuCmd.Parameters.AddWithValue("paid", s.Paid);
            stuCmd.Parameters.AddWithValue("feeStatus", feeStatus);
            await stuCmd.ExecuteNonQueryAsync(ct);
        }

        // Seed COA + balanced journals + notices
        var cashAccId = Guid.CreateVersion7();
        var incomeAccId = Guid.CreateVersion7();
        var expenseAccId = Guid.CreateVersion7();
        var je1Id = Guid.CreateVersion7();
        var je2Id = Guid.CreateVersion7();

        await using (var finCmd = new NpgsqlCommand("""
            INSERT INTO finance.accounts (id, institution_id, code, name_en, name_bn, account_type)
            VALUES
                (@cashId, @inst, '1100', 'Cash at Bank', 'ব্যাংক ও নগদ', 'Asset'),
                (@incId, @inst, '4100', 'Tuition Fee Income', 'টিউশন ফি আয়', 'Income'),
                (@expId, @inst, '5100', 'Staff & Campus Expense', 'বেতন ও ক্যাম্পাস ব্যয়', 'Expense'),
                (gen_random_uuid(), @inst, '1010', 'Cash in Hand', 'নগদ তহবিল', 'Asset'),
                (gen_random_uuid(), @inst, '4010', 'Tuition Revenue', 'টিউশন ফি রাজস্ব', 'Income'),
                (gen_random_uuid(), @inst, '5010', 'Salary Expense', 'বেতন ব্যয়', 'Expense')
            ON CONFLICT (institution_id, code) DO NOTHING;

            INSERT INTO finance.journal_entries (id, institution_id, branch_id, reference_code, reference_serial, source_type, source_id, business_date, status, posted_by)
            VALUES
                (@je1, @inst, @branch, @bcode, 101, 'DEV_SEED_FEE', @je1, CURRENT_DATE, 'POSTED', @actor),
                (@je2, @inst, @branch, @bcode, 102, 'DEV_SEED_EXP', @je2, CURRENT_DATE, 'POSTED', @actor);

            INSERT INTO finance.journal_lines (id, journal_entry_id, institution_id, branch_id, account_id, debit, credit)
            VALUES
                (gen_random_uuid(), @je1, @inst, @branch, @cashId, 24000.00, 0.00),
                (gen_random_uuid(), @je1, @inst, @branch, @incId, 0.00, 24000.00),
                (gen_random_uuid(), @je2, @inst, @branch, @expId, 10000.00, 0.00),
                (gen_random_uuid(), @je2, @inst, @branch, @cashId, 0.00, 10000.00);

            INSERT INTO comms.notices (
                id, institution_id, branch_id, title_en, title_bn, body_en, body_bn,
                audience_scope, is_pinned, is_published, published_by_user_id, published_at
            ) VALUES
                (gen_random_uuid(), @inst, @branch, 'Welcome to Academic Year 2026', 'শিক্ষাবর্ষ ২০২৬-এ স্বাগতম',
                 'Classes start at 8:00 AM sharp.', 'সকাল ৮:০০ টায় ক্লাস শুরু হবে।', 'General', TRUE, TRUE, @actor, NOW()),
                (gen_random_uuid(), @inst, @branch, 'Monthly Faculty Review', 'মাসিক শিক্ষক সমন্বয় সভা',
                 'Teachers meet in Conference Room A on Thursday.', 'বৃহস্পতিবার কনফারেন্স রুম ক-তে শিক্ষকদের সভা।', 'Teachers', FALSE, TRUE, @actor, NOW());
            """, conn, tx))
        {
            finCmd.Parameters.AddWithValue("cashId", cashAccId);
            finCmd.Parameters.AddWithValue("incId", incomeAccId);
            finCmd.Parameters.AddWithValue("expId", expenseAccId);
            finCmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
            finCmd.Parameters.AddWithValue("branch", branchId);
            finCmd.Parameters.AddWithValue("bcode", branchCode);
            finCmd.Parameters.AddWithValue("je1", je1Id);
            finCmd.Parameters.AddWithValue("je2", je2Id);
            finCmd.Parameters.AddWithValue("actor", currentUser.UserId);
            await finCmd.ExecuteNonQueryAsync(ct);
        }

        await tx.CommitAsync(ct);

        return new DevSeedResultDto(false, sampleStudents.Length, 2, sampleStudents.Length, 2);
    }
}
