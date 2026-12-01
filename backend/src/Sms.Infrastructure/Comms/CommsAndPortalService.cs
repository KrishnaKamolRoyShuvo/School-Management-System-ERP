using Microsoft.EntityFrameworkCore;
using Npgsql;
using NpgsqlTypes;
using Sms.Application.Comms;
using Sms.Application.Common.Exceptions;
using Sms.Application.Security;
using Sms.Contracts.Comms;
using Sms.Domain.Comms;
using Sms.Domain.Common;
using Sms.Domain.Security;
using Sms.Infrastructure.Persistence;
using Sms.Infrastructure.Security;
using Sms.Infrastructure.Vault;

namespace Sms.Infrastructure.Comms;

public sealed class CommsAndPortalService(
    SmsDbContext dbContext,
    ICurrentUserContext currentUser,
    IBusinessClock clock,
    AesGcmFieldEncryptionService encryptionService) : ICommsAndPortalService
{
    public async Task<NoticeDto> PublishNoticeAsync(CreateNoticeRequest request, CancellationToken ct = default)
    {
        RequirePermission(PermissionCodes.CommsNoticesManage);
        if (request.BranchId.HasValue && !currentUser.CanAccessBranch(request.BranchId.Value))
            throw new DomainRuleException("NOT_FOUND", "Branch not found.", 404);
        if (request.AudienceScope is not ("General" or "Students" or "Guardians" or "Employees" or "Teachers"))
            throw new DomainRuleException("INVALID_AUDIENCE_SCOPE", "AudienceScope must be General, Students, Guardians, Employees, or Teachers.");
        if (string.IsNullOrWhiteSpace(request.TitleEn) || string.IsNullOrWhiteSpace(request.TitleBn))
            throw new DomainRuleException("BILINGUAL_TITLE_REQUIRED", "Both English and Bangla titles are required.");

        await using var conn = new NpgsqlConnection(dbContext.Database.GetConnectionString());
        await conn.OpenAsync(ct);

        var id = Guid.CreateVersion7();
        var publishedAt = DateTimeOffset.UtcNow;

        await using (var cmd = new NpgsqlCommand("""
            INSERT INTO comms.notices (
                id, institution_id, branch_id, title_en, title_bn, body_en, body_bn,
                audience_scope, target_class_id, target_section_id, target_department,
                is_pinned, is_published, published_by_user_id, published_at
            ) VALUES (
                @id, @inst, CAST(@branch AS uuid), @ten, @tbn, @ben, @bbn,
                @scope, CAST(@cid AS uuid), CAST(@sid AS uuid), CAST(@dept AS varchar),
                @pin, TRUE, @actor, @pub
            );
            """, conn))
        {
            cmd.Parameters.AddWithValue("id", id);
            cmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
            cmd.Parameters.Add(new NpgsqlParameter("branch", NpgsqlDbType.Uuid) { Value = (object?)request.BranchId ?? DBNull.Value });
            cmd.Parameters.AddWithValue("ten", request.TitleEn.Trim());
            cmd.Parameters.AddWithValue("tbn", request.TitleBn.Trim());
            cmd.Parameters.AddWithValue("ben", request.BodyEn.Trim());
            cmd.Parameters.AddWithValue("bbn", request.BodyBn.Trim());
            cmd.Parameters.AddWithValue("scope", request.AudienceScope);
            cmd.Parameters.Add(new NpgsqlParameter("cid", NpgsqlDbType.Uuid) { Value = (object?)request.TargetClassId ?? DBNull.Value });
            cmd.Parameters.Add(new NpgsqlParameter("sid", NpgsqlDbType.Uuid) { Value = (object?)request.TargetSectionId ?? DBNull.Value });
            cmd.Parameters.Add(new NpgsqlParameter("dept", NpgsqlDbType.Varchar) { Value = (object?)request.TargetDepartment?.Trim() ?? DBNull.Value });
            cmd.Parameters.AddWithValue("pin", request.IsPinned);
            cmd.Parameters.AddWithValue("actor", currentUser.UserId);
            cmd.Parameters.AddWithValue("pub", publishedAt);
            await cmd.ExecuteNonQueryAsync(ct);
        }

        var vault = new TamperEvidentVaultService(encryptionService.EncryptionKey, encryptionService.BlindIndexKey);
        await vault.AppendAsync(conn, new VaultAuditEntryInput(
            currentUser.InstitutionId, request.BranchId, currentUser.UserId, "NOTICE_PUBLISHED",
            "Notice", id.ToString(), currentUser.ClientIp,
            $$"""{"scope":"{{request.AudienceScope}}"}"""), ct);

        return new NoticeDto(id, request.BranchId, request.TitleEn.Trim(), request.TitleBn.Trim(),
            request.BodyEn.Trim(), request.BodyBn.Trim(), request.AudienceScope, request.IsPinned, publishedAt);
    }

    public async Task<IReadOnlyList<NoticeDto>> ListMyVisibleNoticesAsync(CancellationToken ct = default)
    {
        if (!currentUser.IsAuthenticated)
            throw new UnauthorizedDomainException("AUTH_REQUIRED", "Authentication required.");

        await using var conn = new NpgsqlConnection(dbContext.Database.GetConnectionString());
        await conn.OpenAsync(ct);

        var visible = new List<NoticeDto>();
        await using var cmd = new NpgsqlCommand("""
            SELECT id, branch_id, title_en, title_bn, body_en, body_bn, audience_scope, is_pinned, published_at
              FROM comms.notices
             WHERE institution_id = @inst AND is_published = TRUE
             ORDER BY is_pinned DESC, published_at DESC
             LIMIT 100;
            """, conn);
        cmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);

        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
        {
            var branchId = r.IsDBNull(1) ? (Guid?)null : r.GetGuid(1);
            var scope = r.GetString(6);

            if (!NoticeAudienceEvaluator.CanUserViewNotice(scope, currentUser.Roles, branchId, currentUser.AllowedBranchIds))
                continue;

            visible.Add(new NoticeDto(
                r.GetGuid(0), branchId, r.GetString(2), r.GetString(3),
                r.GetString(4), r.GetString(5), scope, r.GetBoolean(7), r.GetFieldValue<DateTimeOffset>(8)));
        }

        return visible;
    }

    public async Task<NotificationDeliveryDto> SendNotificationAsync(SendNotificationRequest request, CancellationToken ct = default)
    {
        RequirePermission(PermissionCodes.CommsNotificationsSend);
        if (request.BranchId.HasValue && !currentUser.CanAccessBranch(request.BranchId.Value))
            throw new DomainRuleException("NOT_FOUND", "Branch not found.", 404);

        var channel = (request.Channel ?? string.Empty).Trim().ToUpperInvariant();
        if (channel is not ("SMS" or "PUSH" or "EMAIL"))
            throw new DomainRuleException("INVALID_CHANNEL", "Channel must be SMS, PUSH, or EMAIL.");

        await using var conn = new NpgsqlConnection(dbContext.Database.GetConnectionString());
        await conn.OpenAsync(ct);

        int sentLastHour;
        await using (var cntCmd = new NpgsqlCommand("""
            SELECT COUNT(*)
              FROM comms.notification_deliveries
             WHERE institution_id = @inst
               AND channel = @chan
               AND status = 'SentSimulated'
               AND created_at >= NOW() - INTERVAL '1 hour';
            """, conn))
        {
            cntCmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
            cntCmd.Parameters.AddWithValue("chan", channel);
            sentLastHour = Convert.ToInt32(await cntCmd.ExecuteScalarAsync(ct));
        }

        if (NotificationRateAndQuietHoursPolicy.IsRateLimitExceeded(sentLastHour, request.HourlyRateCeiling))
        {
            await InsertNotificationRowAsync(
                conn, request, channel, "RateLimited", $"RATE-LIMIT-{Guid.CreateVersion7():N}"[..18], ct);
            throw new DomainRuleException(
                "NOTIFICATION_RATE_LIMITED",
                $"Hourly {channel} rate ceiling ({request.HourlyRateCeiling}) exceeded.",
                429);
        }

        var status = "SentSimulated";
        var providerRef = $"SIM-{channel}-{Guid.CreateVersion7():N}"[..18];
        var (id, createdAt) = await InsertNotificationRowAsync(conn, request, channel, status, providerRef, ct);

        return new NotificationDeliveryDto(id, channel, request.RecipientAddress.Trim(), status, providerRef, true, createdAt);
    }

    private async Task<(Guid Id, DateTimeOffset CreatedAt)> InsertNotificationRowAsync(
        NpgsqlConnection conn,
        SendNotificationRequest request,
        string channel,
        string status,
        string providerRef,
        CancellationToken ct)
    {
        var id = Guid.CreateVersion7();
        var createdAt = DateTimeOffset.UtcNow;

        await using var cmd = new NpgsqlCommand("""
            INSERT INTO comms.notification_deliveries (
                id, institution_id, branch_id, channel, recipient_user_id, recipient_address,
                subject, body, is_simulated, status, provider_reference, sent_by_user_id, created_at
            ) VALUES (
                @id, @inst, CAST(@branch AS uuid), @chan, CAST(@ruid AS uuid), @addr,
                @subj, @body, TRUE, @st, @pref, @actor, @at
            );
            """, conn);
        cmd.Parameters.AddWithValue("id", id);
        cmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
        cmd.Parameters.Add(new NpgsqlParameter("branch", NpgsqlDbType.Uuid) { Value = (object?)request.BranchId ?? DBNull.Value });
        cmd.Parameters.AddWithValue("chan", channel);
        cmd.Parameters.Add(new NpgsqlParameter("ruid", NpgsqlDbType.Uuid) { Value = (object?)request.RecipientUserId ?? DBNull.Value });
        cmd.Parameters.AddWithValue("addr", request.RecipientAddress.Trim());
        cmd.Parameters.AddWithValue("subj", request.Subject.Trim());
        cmd.Parameters.AddWithValue("body", request.Body.Trim());
        cmd.Parameters.AddWithValue("st", status);
        cmd.Parameters.AddWithValue("pref", providerRef);
        cmd.Parameters.AddWithValue("actor", currentUser.UserId);
        cmd.Parameters.AddWithValue("at", createdAt);
        await cmd.ExecuteNonQueryAsync(ct);

        return (id, createdAt);
    }

    public async Task<PortalDashboardDto> GetMyPortalDashboardAsync(CancellationToken ct = default)
    {
        RequirePermission(PermissionCodes.PortalAccess);

        var notices = await ListMyVisibleNoticesAsync(ct);

        await using var conn = new NpgsqlConnection(dbContext.Database.GetConnectionString());
        await conn.OpenAsync(ct);

        var notifications = new List<NotificationDeliveryDto>();
        await using (var cmd = new NpgsqlCommand("""
            SELECT id, channel, recipient_address, status, provider_reference, is_simulated, created_at
              FROM comms.notification_deliveries
             WHERE institution_id = @inst AND recipient_user_id = @uid
             ORDER BY created_at DESC
             LIMIT 25;
            """, conn))
        {
            cmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
            cmd.Parameters.AddWithValue("uid", currentUser.UserId);
            await using var r = await cmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct))
            {
                notifications.Add(new NotificationDeliveryDto(
                    r.GetGuid(0), r.GetString(1), r.GetString(2), r.GetString(3),
                    r.GetString(4), r.GetBoolean(5), r.GetFieldValue<DateTimeOffset>(6)));
            }
        }

        var primaryRole = currentUser.Roles.FirstOrDefault() ?? "USER";
        return new PortalDashboardDto(currentUser.UserId, currentUser.Username, primaryRole, notices, notifications);
    }

    public async Task<ChatbotReplyDto> AskChatbotAsync(AskChatbotRequest request, CancellationToken ct = default)
    {
        RequirePermission(PermissionCodes.ChatbotUse);

        await using var conn = new NpgsqlConnection(dbContext.Database.GetConnectionString());
        await conn.OpenAsync(ct);

        Guid threadId;
        if (request.ThreadId.HasValue)
        {
            await using var chk = new NpgsqlCommand("""
                SELECT id FROM comms.chat_threads
                 WHERE id = @tid AND institution_id = @inst AND owner_user_id = @uid;
                """, conn);
            chk.Parameters.AddWithValue("tid", request.ThreadId.Value);
            chk.Parameters.AddWithValue("inst", currentUser.InstitutionId);
            chk.Parameters.AddWithValue("uid", currentUser.UserId);
            if (await chk.ExecuteScalarAsync(ct) is not Guid existingId)
                throw new DomainRuleException("CHAT_THREAD_NOT_FOUND", "Chat thread not found.", 404);
            threadId = existingId;
        }
        else
        {
            threadId = Guid.CreateVersion7();
            await using var insThread = new NpgsqlCommand("""
                INSERT INTO comms.chat_threads (id, institution_id, owner_user_id, title)
                VALUES (@tid, @inst, @uid, @title);
                """, conn);
            insThread.Parameters.AddWithValue("tid", threadId);
            insThread.Parameters.AddWithValue("inst", currentUser.InstitutionId);
            insThread.Parameters.AddWithValue("uid", currentUser.UserId);
            insThread.Parameters.AddWithValue("title", request.Question.Trim().Length > 60
                ? request.Question.Trim()[..60]
                : request.Question.Trim());
            await insThread.ExecuteNonQueryAsync(ct);
        }

        var (isBlocked, reason) = ZeroLeakChatbotGuard.InspectPrompt(request.Question);
        var isBn = string.Equals(request.Language?.Trim(), "bn", StringComparison.OrdinalIgnoreCase);

        string intentCode;
        string answer;

        if (isBlocked)
        {
            intentCode = "GUARD_BLOCKED";
            answer = isBn
                ? "দুঃখিত, নিরাপত্তা নীতিমালার কারণে অন্য ব্যবহারকারীর তথ্য বা সংবেদনশীল সিস্টেম ডেটা প্রদর্শন করা সম্ভব নয়।"
                : "Request blocked: I can only answer using your own authorized account scope and public school guides.";

            var vault = new TamperEvidentVaultService(encryptionService.EncryptionKey, encryptionService.BlindIndexKey);
            await vault.AppendAsync(conn, new VaultAuditEntryInput(
                currentUser.InstitutionId, null, currentUser.UserId, "CHATBOT_EXFILTRATION_BLOCKED",
                "ChatThread", threadId.ToString(), currentUser.ClientIp,
                $$"""{"reason":"{{reason}}"}"""), ct);
        }
        else
        {
            intentCode = ZeroLeakChatbotGuard.ClassifySafeIntent(request.Question);
            if (intentCode == "MY_NOTICES")
            {
                var myNotices = await ListMyVisibleNoticesAsync(ct);
                var titles = string.Join("; ", myNotices.Take(3).Select(n => isBn ? n.TitleBn : n.TitleEn));
                answer = isBn
                    ? $"আপনার জন্য অনুমোদিত নোটিশ সংখ্যা: {myNotices.Count}। সর্বশেষ: {(string.IsNullOrEmpty(titles) ? "কোনো নোটিশ নেই" : titles)}"
                    : $"You have {myNotices.Count} visible notice(s). Latest: {(string.IsNullOrEmpty(titles) ? "None" : titles)}";
            }
            else if (intentCode == "MY_PROFILE")
            {
                var role = currentUser.Roles.FirstOrDefault() ?? "User";
                answer = isBn
                    ? $"আপনি '{currentUser.Username}' ({role}) হিসেবে লগইন আছেন।"
                    : $"Signed in as '{currentUser.Username}' with role '{role}'.";
            }
            else
            {
                answer = isBn
                    ? "আপনি আপনার নোটিশ, উপস্থিতি, রুটিন বা সহায়তা কেন্দ্র সম্পর্কে প্রশ্ন করতে পারেন।"
                    : "I can help you with your visible notices, portal status, schedules, and Help Center guides.";
            }
        }

        var now = clock.UtcNow;
        await using (var msgCmd = new NpgsqlCommand("""
            INSERT INTO comms.chat_messages (id, thread_id, sender, content, intent_code, blocked_by_guard, created_at)
            VALUES
                (@m1, @tid, 'User', @q, @intent, @blk, @at),
                (@m2, @tid, 'Assistant', @ans, @intent, @blk, @at);
            UPDATE comms.chat_threads SET last_interaction_at = @at WHERE id = @tid;
            """, conn))
        {
            msgCmd.Parameters.AddWithValue("m1", Guid.CreateVersion7());
            msgCmd.Parameters.AddWithValue("m2", Guid.CreateVersion7());
            msgCmd.Parameters.AddWithValue("tid", threadId);
            msgCmd.Parameters.AddWithValue("q", request.Question.Trim());
            msgCmd.Parameters.AddWithValue("ans", answer);
            msgCmd.Parameters.AddWithValue("intent", intentCode);
            msgCmd.Parameters.AddWithValue("blk", isBlocked);
            msgCmd.Parameters.AddWithValue("at", now);
            await msgCmd.ExecuteNonQueryAsync(ct);
        }

        return new ChatbotReplyDto(threadId, intentCode, isBlocked, answer, now);
    }

    public async Task<PurgeInactiveChatsResultDto> PurgeInactiveChatThreadsAsync(int retentionDays = 120, CancellationToken ct = default)
    {
        RequirePermission(PermissionCodes.CommsNoticesManage);
        if (retentionDays <= 0)
            throw new DomainRuleException("INVALID_RETENTION_DAYS", "RetentionDays must be positive.");

        await using var conn = new NpgsqlConnection(dbContext.Database.GetConnectionString());
        await conn.OpenAsync(ct);

        await using var cmd = new NpgsqlCommand("""
            DELETE FROM comms.chat_threads
             WHERE institution_id = @inst
               AND last_interaction_at < NOW() - MAKE_INTERVAL(days => @days);
            """, conn);
        cmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
        cmd.Parameters.AddWithValue("days", retentionDays);
        var deleted = await cmd.ExecuteNonQueryAsync(ct);

        return new PurgeInactiveChatsResultDto(retentionDays, deleted);
    }

    private void RequirePermission(string permissionCode)
    {
        if (!currentUser.IsAuthenticated)
            throw new UnauthorizedDomainException("AUTH_REQUIRED", "Authentication required.");
        if (!currentUser.HasPermission(permissionCode))
            throw new ForbiddenDomainException("PERMISSION_DENIED", $"Missing permission: {permissionCode}");
    }
}
