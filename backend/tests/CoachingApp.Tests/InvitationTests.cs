using System.Net.Http.Json;
using System.Text.Json;
using CoachingApp.Core.Entities;
using CoachingApp.Core.Enums;
using CoachingApp.Infrastructure.Services;
using Microsoft.EntityFrameworkCore;

namespace CoachingApp.Tests;

/// <summary>B-011 : invitation d'un adhérent, à travers l'API réelle. Le coach 1 suit l'adhérent 2, le coach 2 suit l'adhérent 1.</summary>
public class InvitationTests : IAsyncLifetime
{
    private ApiTestHost _api = null!;
    public async Task InitializeAsync() => _api = await ApiTestHost.StartAsync("Development");
    public async Task DisposeAsync() => await _api.DisposeAsync();

    private async Task<(int Status, JsonElement Json)> Send(Who who, string method, string url, object? body = null)
    {
        var (status, text) = await _api.SendAsync(who, method, url, body == null ? null : JsonContent.Create(body));
        return (status, text.Length == 0 ? default : JsonDocument.Parse(text).RootElement);
    }

    private async Task<(int Id, string Token)> Invite(Who coach = Who.Coach, object? body = null)
    {
        var (status, json) = await Send(coach, "POST", "/api/invitations", body ?? new { firstName = "Melissa" });
        Assert.Equal(200, status);
        return (json.GetProperty("invitationId").GetInt32(), json.GetProperty("token").GetString()!);
    }

    private Task<(int Status, JsonElement Json)> Accept(Who who, string token, bool end = false, bool measures = false, bool sessions = false, bool photos = false) =>
        Send(who, "POST", "/api/invitations/accept", new { token, endCurrentCoach = end, shareMeasures = measures, shareSessions = sessions, sharePhotos = photos });

    private async Task<string> StatusOf(string token) =>
        (await Send(Who.Anonymous, "GET", $"/api/invitations/by-token/{token}")).Json.GetProperty("status").GetString()!;

    private static string Code(JsonElement json) => json.GetProperty("code").GetString()!;

    /// <summary>L'adhérent 1 n'a plus de coach en cours.</summary>
    private void FreeOtherAdherent() => _api.WithDb(db => db.CoachClients
        .Where(c => c.AdherentId == ApiTestHost.OtherAdherentId).ExecuteUpdate(s => s.SetProperty(c => c.Status, CoachClientStatus.Completed)));

    [Fact]
    public async Task Invitation_is_mailed_with_its_link_and_the_token_is_not_stored()
    {
        var (_, token) = await Invite(body: new { firstName = "Melissa", email = "melissa@test.local", message = "Hâte !" });

        var mail = Assert.Single(_api.Emails.Invitations);
        Assert.Equal(("melissa@test.local", $"http://localhost:5173/invitation/{token}", "Hâte !"), mail);
        _api.WithDb(db =>
        {
            var i = db.Invitations.Single();
            Assert.NotEqual(token, i.TokenHash);
            Assert.Equal(TimeSpan.FromDays(7), i.ExpiresAt - i.CreatedAt);
            Assert.Equal(1, db.CoachClients.Count(c => c.CoachId == ApiTestHost.CoachId)); // rien ne démarre avant l'acceptation
        });
        var (status, json) = await Send(Who.Anonymous, "GET", $"/api/invitations/by-token/{token}");
        Assert.Equal((200, "Pending", "Coach 1"), (status, json.GetProperty("status").GetString(), json.GetProperty("coachName").GetString()));
    }

    [Fact]
    public async Task Without_an_address_no_mail_is_sent()
    {
        await Invite();
        Assert.Empty(_api.Emails.Invitations);
    }

    [Theory]
    [InlineData("""{"firstName":"  "}""")]
    [InlineData("""{"firstName":"A","email":"pas-une-adresse"}""")]
    [InlineData("""{"firstName":"A","startDate":"2027-02-01","plannedEndDate":"2027-01-01"}""")]
    public async Task Invalid_invitation_is_refused(string json) =>
        Assert.Equal(400, (await Send(Who.Coach, "POST", "/api/invitations", JsonDocument.Parse(json).RootElement)).Status);

    [Fact]
    public async Task Accepting_starts_the_relation_and_the_link_works_once()
    {
        FreeOtherAdherent();
        var (_, token) = await Invite();
        Assert.Equal(200, (await Accept(Who.OtherAdherent, token)).Status);
        _api.WithDb(db => Assert.Equal(CoachClientStatus.Active, db.CoachClients
            .Single(c => c.CoachId == ApiTestHost.CoachId && c.AdherentId == ApiTestHost.OtherAdherentId).Status));

        Assert.Equal("Accepted", await StatusOf(token));
        var again = await Accept(Who.Adherent, token);
        Assert.Equal((410, "accepted"), (again.Status, Code(again.Json)));
    }

    [Fact]
    public async Task Two_simultaneous_acceptances_start_one_relation()
    {
        FreeOtherAdherent();
        var (_, token) = await Invite();
        var results = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => Accept(Who.OtherAdherent, token)));
        Assert.Single(results, r => r.Status == 200);
        _api.WithDb(db => Assert.Equal(1, db.CoachClients.Count(c => c.CoachId == ApiTestHost.CoachId && c.AdherentId == ApiTestHost.OtherAdherentId)));
    }

    [Fact]
    public async Task Link_expires_after_seven_days()
    {
        FreeOtherAdherent();
        var (_, token) = await Invite();
        var start = _api.Clock.GetUtcNow();
        _api.Clock.Set(start.AddDays(7).AddSeconds(-1));
        Assert.Equal("Pending", await StatusOf(token));
        _api.Clock.Set(start.AddDays(7));
        Assert.Equal("Expired", await StatusOf(token));
        Assert.Equal(410, (await Accept(Who.OtherAdherent, token)).Status);
    }

    [Fact]
    public async Task Coach_can_cancel_only_his_own_pending_invitation()
    {
        FreeOtherAdherent();
        var (id, token) = await Invite();
        Assert.Equal(404, (await Send(Who.OtherCoach, "DELETE", $"/api/invitations/{id}")).Status);
        Assert.Equal(0, (await Send(Who.OtherCoach, "GET", "/api/invitations")).Json.GetArrayLength());
        Assert.Equal(1, (await Send(Who.Coach, "GET", "/api/invitations")).Json.GetArrayLength());

        Assert.Equal(204, (await Send(Who.Coach, "DELETE", $"/api/invitations/{id}")).Status);
        var after = await Send(Who.Anonymous, "GET", $"/api/invitations/by-token/{token}");
        Assert.Equal("Canceled", after.Json.GetProperty("status").GetString());
        Assert.Equal(JsonValueKind.Null, after.Json.GetProperty("coachName").ValueKind);
        Assert.Equal(410, (await Accept(Who.OtherAdherent, token)).Status);

        var (accepted, used) = await Invite();
        await Accept(Who.OtherAdherent, used);
        Assert.Equal(404, (await Send(Who.Coach, "DELETE", $"/api/invitations/{accepted}")).Status);
    }

    [Fact]
    public async Task Declined_invitation_cannot_be_accepted()
    {
        FreeOtherAdherent();
        var (_, token) = await Invite();
        Assert.Equal(204, (await Send(Who.Anonymous, "POST", "/api/invitations/decline", new { token })).Status);
        Assert.Equal(410, (await Accept(Who.OtherAdherent, token)).Status);
        Assert.Equal("Declined", (await Send(Who.Coach, "GET", "/api/invitations")).Json[0].GetProperty("status").GetString());
    }

    [Fact]
    public async Task Only_a_signed_in_adherent_accepts_and_unknown_links_are_404()
    {
        var (_, token) = await Invite();
        Assert.Equal(401, (await Accept(Who.Anonymous, token)).Status);
        Assert.Equal(403, (await Accept(Who.OtherCoach, token)).Status);
        Assert.Equal(404, (await Accept(Who.OtherAdherent, "inconnu")).Status);
        Assert.Equal(404, (await Send(Who.Anonymous, "GET", "/api/invitations/by-token/inconnu")).Status);
    }

    [Fact]
    public async Task Changing_coach_needs_confirmation_and_never_tells_who_the_new_one_is()
    {
        var (_, token) = await Invite();
        var refused = await Accept(Who.OtherAdherent, token);
        Assert.Equal((409, "has_active_coach"), (refused.Status, Code(refused.Json)));
        Assert.Equal("Pending", await StatusOf(token)); // le refus ne consomme pas le lien

        Assert.Equal(200, (await Accept(Who.OtherAdherent, token, end: true)).Status);
        var old = 0;
        _api.WithDb(db =>
        {
            var relations = db.CoachClients.Where(c => c.AdherentId == ApiTestHost.OtherAdherentId).ToList();
            var ended = relations.Single(c => c.CoachId == ApiTestHost.OtherCoachId);
            old = ended.CoachClientId;
            Assert.Equal((CoachClientStatus.Inactive, true), (ended.Status, ended.EndDate != null));
            Assert.Equal(CoachClientStatus.Active, relations.Single(c => c.CoachId == ApiTestHost.CoachId).Status);
        });

        var (_, profile) = await _api.SendAsync(Who.OtherCoach, "GET", $"/api/coachclients/{old}/profile");
        Assert.DoesNotContain("Coach 1", profile);

        // L'ancien coach ne peut pas relancer le suivi, et la réponse ne parle pas d'un autre coach.
        var resume = await Send(Who.OtherCoach, "PATCH", $"/api/coachclients/{old}/status", new { status = "Active" });
        Assert.Equal((409, "needs_invitation"), (resume.Status, Code(resume.Json)));
        Assert.DoesNotContain("autre coach", resume.Json.GetProperty("message").GetString());
    }

    [Fact]
    public async Task A_paused_coach_still_counts_as_the_current_one()
    {
        _api.WithDb(db => db.CoachClients.ExecuteUpdate(s => s.SetProperty(c => c.Status, CoachClientStatus.Paused)));
        var (_, token) = await Invite();
        Assert.Equal("has_active_coach", Code((await Accept(Who.OtherAdherent, token)).Json));
    }

    [Fact]
    public async Task The_same_coach_cannot_be_joined_twice_but_can_come_back()
    {
        var (_, token) = await Invite();
        Assert.Equal("already_linked", Code((await Accept(Who.Adherent, token, end: true)).Json));

        _api.WithDb(db => db.CoachClients.Where(c => c.CoachClientId == _api.Relation).ExecuteUpdate(s => s.SetProperty(c => c.Status, CoachClientStatus.Completed)));
        Assert.Equal(200, (await Accept(Who.Adherent, token)).Status);
        _api.WithDb(db => Assert.Equal(CoachClientStatus.Active, db.CoachClients.Single(c => c.CoachId == ApiTestHost.CoachId).Status));
    }

    [Fact]
    public async Task Database_refuses_a_second_ongoing_coach()
    {
        await Task.CompletedTask;
        _api.WithDb(db =>
        {
            db.CoachClients.Add(new CoachClient { CoachId = ApiTestHost.OtherCoachId, AdherentId = ApiTestHost.AdherentId, Status = CoachClientStatus.Paused });
            Assert.Throws<DbUpdateException>(() => db.SaveChanges());
        });
        _api.WithDb(db =>
        {
            db.CoachClients.Add(new CoachClient { CoachId = ApiTestHost.OtherCoachId, AdherentId = ApiTestHost.AdherentId, Status = CoachClientStatus.Completed });
            db.SaveChanges();
        });
    }

    [Theory]
    [InlineData(true)]  // palier du coach
    [InlineData(false)] // sans palier : limite du premier palier
    public async Task Client_limit_is_checked_when_inviting_and_when_accepting(bool withTier)
    {
        FreeOtherAdherent();
        var (_, token) = await Invite();
        _api.WithDb(db =>
        {
            if (withTier)
            {
                var tier = db.SubscriptionTiers.First();
                tier.MaxClients = 1;
                db.Coaches.Find(ApiTestHost.CoachId)!.SubscriptionTierId = tier.SubscriptionTierId;
            }
            else
                for (var i = 0; i < InvitationService.DefaultMaxClients - 1; i++)
                    db.CoachClients.Add(new CoachClient { CoachId = ApiTestHost.CoachId, Adherent = new Adherent { Name = "x", Email = $"x{i}@test.local", PasswordHash = "x" } });
            db.SaveChanges();
        });

        var accept = await Accept(Who.OtherAdherent, token);
        Assert.Equal((409, "coach_full"), (accept.Status, Code(accept.Json)));
        Assert.Equal("Pending", await StatusOf(token));
        Assert.Equal("coach_full", Code((await Send(Who.Coach, "POST", "/api/invitations", new { firstName = "A" })).Json));
    }

    [Fact]
    public async Task A_coach_cannot_send_more_than_thirty_invitations_a_day()
    {
        for (var i = 0; i < InvitationService.MaxPerDay; i++) await Invite();
        Assert.Equal(429, (await Send(Who.Coach, "POST", "/api/invitations", new { firstName = "A" })).Status);
        _api.Clock.Set(_api.Clock.GetUtcNow().AddDays(1).AddMinutes(1));
        await Invite();
    }

    [Theory]
    [InlineData(false, false, false)]
    [InlineData(true, false, false)]
    [InlineData(false, true, false)]
    [InlineData(false, false, true)]
    public async Task New_coach_sees_only_what_the_adherent_shares(bool measures, bool sessions, bool photos)
    {
        // Passé de l'adhérent 1 avec le coach 2 : pesée, photo, séance faite, note et message.
        _api.WithDb(db =>
        {
            var past = db.CoachClients.Single(c => c.CoachId == ApiTestHost.OtherCoachId);
            var adherent = db.Adherents.Find(ApiTestHost.OtherAdherentId)!;
            adherent.InitialWeight = 81.5m;
            var workout = new WorkoutSession { CoachId = ApiTestHost.OtherCoachId, Name = "Jambes secrètes", Category = "LowerBody", CoverImageUrl = "/x.jpg" };
            var conversation = new Conversation { CoachClientId = past.CoachClientId };
            conversation.Messages.Add(new Message { SenderId = 1, SenderType = SenderType.Adherent, MessageText = "message prive" });
            db.AddRange(conversation, workout,
                new IntakePhoto { AdherentId = adherent.AdherentId, PhotoUrl = "/intake.jpg", UploadedAt = DateTime.UtcNow.AddDays(-20) },
                new ScheduledWorkoutSession { WorkoutSession = workout, AdherentId = adherent.AdherentId, ScheduledDate = DateTime.UtcNow.AddDays(-5), Status = "completed" },
                new ProgressReport { CoachClientId = past.CoachClientId, WeekNumber = 1, ReportDate = DateTime.UtcNow.AddDays(-6), CurrentWeight = 79.25m,
                    Notes = "note privee", ProgressPhotos = [new ProgressPhoto { PhotoUrl = "/suivi.jpg" }] });
            db.SaveChanges();
        });

        var (_, token) = await Invite();
        var (status, relation) = await Accept(Who.OtherAdherent, token, true, measures, sessions, photos);
        Assert.Equal(200, status);
        var (profileStatus, profile) = await _api.SendAsync(Who.Coach, "GET", $"/api/coachclients/{relation.GetProperty("coachClientId").GetInt32()}/profile");
        Assert.Equal(200, profileStatus);

        Assert.Equal(measures, profile.Contains("79.25"));
        Assert.Equal(measures, profile.Contains("81.5"));
        Assert.Equal(photos, profile.Contains("/suivi.jpg"));
        Assert.Equal(photos, profile.Contains("/intake.jpg"));
        Assert.Equal(sessions, profile.Contains("Jambes secr"));
        Assert.DoesNotContain("note privee", profile);
        Assert.DoesNotContain("message prive", profile);
        Assert.DoesNotContain("Coach 2", profile);

        var (_, list) = await _api.SendAsync(Who.Coach, "GET", "/api/coachclients/my-clients");
        Assert.Equal(measures, list.Contains("81.5"));
    }
}
