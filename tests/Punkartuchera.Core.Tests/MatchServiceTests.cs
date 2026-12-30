using Punkartuchera.Core.Matches;
using Punkartuchera.Core.Models;
using Punkartuchera.Core.Rules;
using Punkartuchera.Core.Sharing;
using Punkartuchera.Core.Storage;
using Punkartuchera.Relay.Contracts;

namespace Punkartuchera.Core.Tests;

public class MatchServiceTests
{
    private static readonly RulebookCatalog Rules = new(RulebookLoader.LoadEmbedded());

    private readonly FakeRelayServer _server = new();
    private readonly Device _host;
    private readonly Device _guest;

    public MatchServiceTests()
    {
        _host = new Device(_server);
        _guest = new Device(_server);
    }

    [Fact]
    public async Task Players_get_each_others_band_without_ammo()
    {
        var hostBand = await _host.AddBandAsync("Los Oxidados", "Morro", "Chispas");
        var guestBand = await _guest.AddBandAsync("Las Ratas", "Roedora");

        var created = await _host.Matches.CreateOnlineAsync(hostBand.Id);
        Assert.Equal(MatchMode.Host, created.Mode);
        Assert.False(created.HasRival);

        await _guest.Matches.JoinOnlineAsync(created.Code!.ToLowerInvariant(), guestBand.Id);

        var atGuest = _guest.Matches.Current!;
        var atHost = _host.Matches.Current!;
        Assert.Equal("Los Oxidados", atGuest.RivalBandName);
        Assert.Equal(["Morro", "Chispas"], atGuest.Rival.Select(m => m.Name));
        Assert.Equal("Las Ratas", atHost.RivalBandName);
        Assert.Equal(RelayStatus.Online, _guest.Matches.Connection);

        var copy = await _guest.Bands.GetAsync(atGuest.RivalBandId!.Value);
        Assert.True(copy!.IsReadOnly);
        Assert.All(copy.Members, m => Assert.Equal(0, m.Ammo));
    }

    [Fact]
    public async Task Member_status_and_rounds_reach_the_rival()
    {
        await StartOnlineAsync();

        await _host.Matches.SetMemberAsync(MatchSide.Own, 1, down: true);
        await _host.Matches.SetMemberAsync(MatchSide.Own, 0, activated: true);
        Assert.True(_guest.Matches.Current!.Rival[1].Down);
        Assert.True(_guest.Matches.Current.Rival[0].Activated);

        await _guest.Matches.SetRoundAsync(2);

        Assert.Equal(2, _host.Matches.Current!.Round);
        Assert.False(_host.Matches.Current.Own[0].Activated);
        Assert.False(_guest.Matches.Current.Rival[0].Activated);
        Assert.True(_guest.Matches.Current.Rival[1].Down);
    }

    [Fact]
    public async Task Rival_members_can_only_be_marked_by_their_owner()
    {
        await StartOnlineAsync();

        await Assert.ThrowsAsync<MatchException>(() => _guest.Matches.SetMemberAsync(MatchSide.Rival, 0, down: true));
    }

    [Fact]
    public async Task Reconnecting_catches_up_with_what_was_missed()
    {
        await StartOnlineAsync();

        await _guest.Relay.DropAsync();
        await _host.Matches.SetRoundAsync(3);
        await _host.Matches.SetMemberAsync(MatchSide.Own, 0, down: true);
        Assert.Equal(1, _guest.Matches.Current!.Round);
        Assert.Equal(RelayStatus.Offline, _guest.Matches.Connection);

        await _guest.Matches.ReconnectAsync();

        Assert.Equal(3, _guest.Matches.Current.Round);
        Assert.True(_guest.Matches.Current.Rival[0].Down);
    }

    [Fact]
    public async Task Concurrent_round_changes_settle_on_the_same_round()
    {
        await StartOnlineAsync();

        await _guest.Relay.DropAsync();
        await _host.Matches.SetRoundAsync(2);
        await _guest.Matches.SetRoundAsync(4);
        Assert.Equal(2, _host.Matches.Current!.Round);
        await _guest.Matches.ReconnectAsync();

        // Mismo reloj en los dos: gana la ronda más alta, y los dos acaban igual.
        Assert.Equal(4, _guest.Matches.Current!.Round);
        Assert.Equal(4, _host.Matches.Current!.Round);
    }

    [Fact]
    public async Task Ending_the_match_closes_it_for_the_rival()
    {
        await StartOnlineAsync();

        await _host.Matches.EndAsync();

        Assert.Null(_host.Matches.Current);
        Assert.True(_guest.Matches.Current!.ClosedByRival);
        Assert.Equal(RelayStatus.Offline, _guest.Matches.Connection);
        Assert.Null(await _host.Store.GetCurrentIdAsync());
        Assert.Empty(await _host.Store.GetAllAsync());
    }

    [Theory]
    [InlineData("no es json")]
    [InlineData("{\"type\":\"hack\"}")]
    [InlineData("{\"type\":\"round\",\"round\":500,\"stamp\":99}")]
    [InlineData("{\"type\":\"round\",\"round\":-1,\"stamp\":99}")]
    [InlineData("{\"type\":\"hello\",\"band\":\"PKB1:ESTONOESUNABANDA\"}")]
    [InlineData("{\"type\":\"status\"}")]
    [InlineData("{\"type\":\"round\",\"round\":7,\"stamp\":99}")]
    [InlineData("{\"type\":\"status\",\"members\":[],\"score\":-3}")]
    [InlineData("{\"type\":\"ready\",\"ready\":2}")]
    [InlineData("{\"type\":\"ready\",\"ready\":9,\"stamp\":0}")]
    [InlineData("{\"type\":\"mission\",\"mission\":\"gasofa-barata\"}")]
    [InlineData("{\"type\":\"status\",\"members\":[],\"counters\":{\"ambrosia\":5000}}")]
    public async Task Bad_messages_from_the_rival_are_ignored(string message)
    {
        await StartOnlineAsync();
        var before = System.Text.Json.JsonSerializer.Serialize(_guest.Matches.Current, MatchJsonContext.Default.ActiveMatch!);

        await _guest.Relay.DeliverAsync(message);

        var after = System.Text.Json.JsonSerializer.Serialize(_guest.Matches.Current, MatchJsonContext.Default.ActiveMatch!);
        Assert.Equal(before, after);
    }

    [Fact]
    public async Task Too_many_members_in_a_status_are_rejected()
    {
        await StartOnlineAsync();
        var flags = string.Join(',', Enumerable.Repeat("{\"a\":true,\"d\":true}", MatchMessage.MaxMembers + 1));

        await _guest.Relay.DeliverAsync($"{{\"type\":\"status\",\"members\":[{flags}]}}");

        Assert.All(_guest.Matches.Current!.Rival, m => Assert.False(m.Down));
    }

    [Fact]
    public async Task The_rival_cannot_swap_bands_mid_match()
    {
        await StartOnlineAsync();
        var other = await _host.AddBandAsync("Otra banda", "Intruso");
        var payload = BandQrCodec.Encode(other, Rules.Stats.Select(s => s.Key).ToList()).Text;
        var bandsBefore = (await _guest.Bands.GetAllAsync()).Count;

        await _guest.Relay.DeliverAsync(MatchMessage.Serialize(new MatchMessage { Type = MessageTypes.Hello, Band = payload }));

        Assert.Equal("Los Oxidados", _guest.Matches.Current!.RivalBandName);
        Assert.Equal(bandsBefore, (await _guest.Bands.GetAllAsync()).Count);
    }

    [Theory]
    [InlineData("ABC")]
    [InlineData("ABCDE0")]
    [InlineData("ABCDEFG")]
    public async Task Malformed_codes_are_rejected_before_asking_the_relay(string code)
    {
        var band = await _guest.AddBandAsync("Las Ratas", "Roedora");

        await Assert.ThrowsAsync<MatchException>(() => _guest.Matches.JoinOnlineAsync(code, band.Id));
        Assert.Equal(0, _server.JoinAttempts);
    }

    [Fact]
    public async Task Unknown_code_gives_a_clear_error()
    {
        var band = await _guest.AddBandAsync("Las Ratas", "Roedora");

        var error = await Assert.ThrowsAsync<MatchException>(() => _guest.Matches.JoinOnlineAsync("ABCDEF", band.Id));
        Assert.Contains("código", error.Message);
    }

    [Fact]
    public async Task Rival_bands_cannot_play_online()
    {
        var band = await _host.AddBandAsync("Prestada", "Alguien");
        band.Ownership = BandOwnership.Rival;
        await _host.Bands.SaveAsync(band);

        await Assert.ThrowsAsync<MatchException>(() => _host.Matches.CreateOnlineAsync(band.Id));
    }

    [Fact]
    public async Task Infiltrated_member_stays_hidden_for_the_rival_until_it_appears()
    {
        await StartOnlineAsync();
        var appeared = new List<int>();
        _guest.Matches.RivalAppeared += appeared.Add;

        await _host.Matches.SetMemberAsync(MatchSide.Own, 1, hidden: true);
        Assert.True(_host.Matches.Current!.Own[1].Hidden);
        Assert.True(_guest.Matches.Current!.Rival[1].Hidden);
        Assert.Empty(appeared);

        await _guest.Matches.SetRoundAsync(2);
        await _host.Matches.SetMemberAsync(MatchSide.Own, 1, hidden: false);

        Assert.False(_guest.Matches.Current.Rival[1].Hidden);
        Assert.Equal([1], appeared);
    }

    [Fact]
    public async Task Infiltrating_only_works_in_the_first_round_and_survives_a_reload()
    {
        var own = await _host.AddBandAsync("Los Oxidados", "Morro", "Chispas");
        var rival = await _host.AddBandAsync("Las Ratas", "Roedora");
        await _host.Matches.StartLocalAsync(own.Id, rival.Id);

        await _host.Matches.SetMemberAsync(MatchSide.Own, 0, activated: true);
        await _host.Matches.SetMemberAsync(MatchSide.Own, 0, hidden: true);
        Assert.False(_host.Matches.Current!.Own[0].Activated);

        await _host.Matches.SetRoundAsync(2);
        await _host.Matches.SetMemberAsync(MatchSide.Own, 1, hidden: true);

        var reloaded = new MatchService(_host.Store, new FakeRelay(_server), _host.Bands, _host.Exchange, _host.Photos);
        var match = await reloaded.RestoreAsync();
        Assert.True(match!.Own[0].Hidden);
        Assert.False(match.Own[1].Hidden);
    }

    [Fact]
    public void Visible_members_do_not_send_the_hidden_flag()
    {
        var json = MatchMessage.Serialize(new MatchMessage { Type = MessageTypes.Status, Members = [new MemberFlags(), new MemberFlags { Hidden = true }] });

        Assert.Equal(1, json.Split("\"h\"").Length - 1);
        Assert.True(MatchMessage.TryParse(json)!.Members![1].Hidden);
    }

    [Fact]
    public async Task Local_match_tracks_both_bands_and_survives_a_reload()
    {
        var own = await _host.AddBandAsync("Los Oxidados", "Morro", "Chispas");
        var rival = await _host.AddBandAsync("Las Ratas", "Roedora");

        await _host.Matches.StartLocalAsync(own.Id, rival.Id);
        await _host.Matches.SetMemberAsync(MatchSide.Rival, 0, down: true);
        await _host.Matches.SetMemberAsync(MatchSide.Own, 0, activated: true);
        await _host.Matches.SetRoundAsync(2);

        var reloaded = new MatchService(_host.Store, new FakeRelay(_server), _host.Bands, _host.Exchange, _host.Photos);
        var match = await reloaded.RestoreAsync();

        Assert.Equal(MatchMode.Local, match!.Mode);
        Assert.Equal(2, match.Round);
        Assert.True(match.Rival[0].Down);
        Assert.False(match.Own[0].Activated);
    }

    [Fact]
    public async Task Without_a_relay_only_local_matches_are_offered()
    {
        var bands = new InMemoryBandRepository();
        var photos = new InMemoryPhotoStore();
        var service = new MatchService(new InMemorySavedMatchStore(), new DisabledMatchRelay(), bands, new BandExchangeService(bands, photos, Rules), photos);

        Assert.False(service.SupportsOnlineMatches);
        await Assert.ThrowsAsync<MatchException>(() => service.CreateOnlineAsync(Guid.NewGuid()));
    }

    [Fact]
    public async Task Score_and_counters_reach_the_rival_but_only_the_owner_changes_them()
    {
        await StartOnlineAsync();

        await _host.Matches.SetScoreAsync(MatchSide.Own, 3);
        await _host.Matches.SetCountersAsync(MatchSide.Own, new Dictionary<string, int> { ["ambrosia"] = 4, ["dosis@0"] = 1 });

        var atGuest = _guest.Matches.Current!;
        Assert.Equal(3, atGuest.RivalScore);
        Assert.Equal(4, atGuest.RivalCounters["ambrosia"]);
        Assert.Equal(1, atGuest.RivalCounters["dosis@0"]);
        Assert.Equal(0, atGuest.OwnScore);

        await Assert.ThrowsAsync<MatchException>(() => _guest.Matches.SetScoreAsync(MatchSide.Rival, 0));
        await Assert.ThrowsAsync<MatchException>(() => _guest.Matches.SetCountersAsync(MatchSide.Rival, new Dictionary<string, int> { ["ambrosia"] = 0 }));
    }

    [Fact]
    public async Task A_match_lasts_six_rounds_and_closing_the_last_one_ends_it_for_both()
    {
        await StartOnlineAsync();

        await _host.Matches.SetRoundAsync(9);
        Assert.Equal(ActiveMatch.MaxRound, _host.Matches.Current!.Round);
        Assert.Equal(6, ActiveMatch.MaxRound);

        await _guest.Matches.FinishAsync();
        Assert.True(_guest.Matches.Current!.Over);
        Assert.True(_host.Matches.Current.Over);

        // Reabrir la última ronda deshace el final en los dos móviles.
        await _host.Matches.SetRoundAsync(6);
        Assert.False(_host.Matches.Current.Over);
        Assert.False(_guest.Matches.Current.Over);
    }

    [Fact]
    public async Task Local_match_keeps_both_scores_and_counters()
    {
        var own = await _host.AddBandAsync("Los Oxidados", "Morro");
        var rival = await _host.AddBandAsync("Las Ratas", "Roedora");
        await _host.Matches.StartLocalAsync(own.Id, rival.Id);

        await _host.Matches.SetScoreAsync(MatchSide.Rival, 2);
        await _host.Matches.SetCountersAsync(MatchSide.Rival, new Dictionary<string, int> { ["mojo"] = 6 });

        var reloaded = new MatchService(_host.Store, new FakeRelay(_server), _host.Bands, _host.Exchange, _host.Photos);
        var match = await reloaded.RestoreAsync();
        Assert.Equal(2, match!.RivalScore);
        Assert.Equal(6, match.RivalCounters["mojo"]);
    }

    [Fact]
    public async Task The_same_band_can_play_on_both_sides_and_each_side_is_tracked_apart()
    {
        var band = await _host.AddBandAsync("Los Oxidados", "Morro", "Chispas");

        var match = await _host.Matches.StartLocalAsync(band.Id, band.Id);
        await _host.Matches.SetMemberAsync(MatchSide.Rival, 0, down: true);

        Assert.Equal(band.Id, match.OwnBandId);
        Assert.Equal(band.Id, match.RivalBandId);
        Assert.False(match.Own[0].Down);
        Assert.True(match.Rival[0].Down);
    }

    [Fact]
    public async Task Starting_another_match_keeps_the_first_one_saved_to_resume_later()
    {
        var own = await _host.AddBandAsync("Los Oxidados", "Morro", "Chispas");
        var rival = await _host.AddBandAsync("Las Ratas", "Roedora");
        var third = await _host.AddBandAsync("Los Mutis", "Bulto");

        var first = await _host.Matches.StartLocalAsync(own.Id, rival.Id);
        await _host.Matches.SetRoundAsync(3);
        await _host.Matches.SetMemberAsync(MatchSide.Rival, 0, down: true);
        var second = await _host.Matches.StartLocalAsync(own.Id, third.Id);

        var saved = await _host.Matches.GetSavedAsync();
        Assert.Equal([second.Id, first.Id], saved.Select(m => m.Id));

        var resumed = await _host.Matches.ResumeAsync(first.Id);
        Assert.Equal(3, resumed.Round);
        Assert.True(resumed.Rival[0].Down);

        // Al abrir la app otra vez sale la última que estaba en pantalla.
        var reloaded = new MatchService(_host.Store, new FakeRelay(_server), _host.Bands, _host.Exchange, _host.Photos);
        Assert.Equal(first.Id, (await reloaded.RestoreAsync())!.Id);
        Assert.Equal(2, (await reloaded.GetSavedAsync()).Count);
    }

    [Fact]
    public async Task Leaving_a_match_for_later_keeps_it_saved_but_off_screen()
    {
        var own = await _host.AddBandAsync("Los Oxidados", "Morro");
        var rival = await _host.AddBandAsync("Las Ratas", "Roedora");
        var match = await _host.Matches.StartLocalAsync(own.Id, rival.Id);

        await _host.Matches.PauseAsync();

        Assert.Null(_host.Matches.Current);
        Assert.Null(await _host.Store.GetCurrentIdAsync());
        Assert.Equal(match.Id, Assert.Single(await _host.Matches.GetSavedAsync()).Id);
    }

    [Fact]
    public async Task Mission_is_anchored_to_the_match_and_can_be_dropped()
    {
        var own = await _host.AddBandAsync("Los Oxidados", "Morro");
        var rival = await _host.AddBandAsync("Las Ratas", "Roedora");
        var match = await _host.Matches.StartLocalAsync(own.Id, rival.Id);

        await _host.Matches.SetMissionAsync("gasofa-barata");
        Assert.Equal("gasofa-barata", (await _host.Store.GetAsync(match.Id))!.MissionId);

        await Assert.ThrowsAsync<MatchException>(() => _host.Matches.SetMissionAsync("inventada"));
        Assert.Equal("gasofa-barata", _host.Matches.Current!.MissionId);

        await _host.Matches.SetMissionAsync(null);
        Assert.Null((await _host.Store.GetAsync(match.Id))!.MissionId);
    }

    [Fact]
    public async Task Online_the_round_passes_only_when_both_players_are_ready()
    {
        await StartOnlineAsync();

        await _host.Matches.RequestRoundAsync(2);
        Assert.Equal(1, _host.Matches.Current!.Round);
        Assert.Equal(2, _host.Matches.Current.OwnReady);
        Assert.Equal(2, _guest.Matches.Current!.RivalReady);
        Assert.Equal(1, _guest.Matches.Current.Round);

        await _guest.Matches.RequestRoundAsync(2);

        Assert.Equal(2, _host.Matches.Current.Round);
        Assert.Equal(2, _guest.Matches.Current.Round);
        Assert.Null(_host.Matches.Current.OwnReady);
        Assert.Null(_host.Matches.Current.RivalReady);
        Assert.Null(_guest.Matches.Current.OwnReady);
        Assert.Null(_guest.Matches.Current.RivalReady);
    }

    [Fact]
    public async Task Going_back_a_round_also_needs_both_players()
    {
        await StartOnlineAsync();
        await _host.Matches.SetRoundAsync(3);

        await _guest.Matches.RequestRoundAsync(2);
        Assert.Equal(3, _host.Matches.Current!.Round);

        await _host.Matches.RequestRoundAsync(2);
        Assert.Equal(2, _host.Matches.Current.Round);
        Assert.Equal(2, _guest.Matches.Current!.Round);
    }

    [Fact]
    public async Task Readiness_can_be_cancelled()
    {
        await StartOnlineAsync();

        await _host.Matches.RequestRoundAsync(2);
        await _host.Matches.CancelReadyAsync();
        Assert.Null(_host.Matches.Current!.OwnReady);
        Assert.Null(_guest.Matches.Current!.RivalReady);

        await _guest.Matches.RequestRoundAsync(2);
        Assert.Equal(1, _host.Matches.Current.Round);
        Assert.Equal(1, _guest.Matches.Current.Round);
    }

    [Fact]
    public async Task Readiness_survives_a_dropped_connection()
    {
        await StartOnlineAsync();

        await _guest.Relay.DropAsync();
        await _host.Matches.RequestRoundAsync(2);
        Assert.Null(_guest.Matches.Current!.RivalReady);

        await _guest.Matches.ReconnectAsync();
        Assert.Equal(2, _guest.Matches.Current.RivalReady);

        await _guest.Matches.RequestRoundAsync(2);
        Assert.Equal(2, _host.Matches.Current!.Round);
        Assert.Equal(2, _guest.Matches.Current.Round);
    }

    [Fact]
    public async Task Both_ready_while_cut_off_pass_the_round_on_reconnecting()
    {
        await StartOnlineAsync();

        await _guest.Relay.DropAsync();
        await _host.Matches.RequestRoundAsync(2);
        await _guest.Matches.RequestRoundAsync(2);
        Assert.Equal(1, _guest.Matches.Current!.Round);

        await _guest.Matches.ReconnectAsync();

        Assert.Equal(2, _host.Matches.Current!.Round);
        Assert.Equal(2, _guest.Matches.Current.Round);
        Assert.Null(_host.Matches.Current.OwnReady);
        Assert.Null(_guest.Matches.Current.OwnReady);
    }

    [Fact]
    public async Task Readiness_for_a_round_that_already_changed_is_ignored()
    {
        await StartOnlineAsync();

        await _host.Matches.RequestRoundAsync(2);
        await _guest.Matches.FinishAsync();
        Assert.Null(_host.Matches.Current!.OwnReady);
        Assert.Null(_guest.Matches.Current!.RivalReady);

        await _host.Relay.DeliverAsync("""{"type":"ready","ready":2,"stamp":0}""");
        Assert.Null(_host.Matches.Current.RivalReady);
    }

    [Fact]
    public async Task Local_match_passes_the_round_straight_away()
    {
        var own = await _host.AddBandAsync("Los Oxidados", "Morro");
        var rival = await _host.AddBandAsync("Las Ratas", "Roedora");
        await _host.Matches.StartLocalAsync(own.Id, rival.Id);

        await _host.Matches.RequestRoundAsync(2);

        Assert.Equal(2, _host.Matches.Current!.Round);
        Assert.Null(_host.Matches.Current.OwnReady);
    }

    [Fact]
    public async Task Mission_is_shared_and_either_player_can_change_it()
    {
        var hostBand = await _host.AddBandAsync("Los Oxidados", "Morro");
        var guestBand = await _guest.AddBandAsync("Las Ratas", "Roedora");
        var created = await _host.Matches.CreateOnlineAsync(hostBand.Id);
        await _host.Matches.SetStartingMissionAsync("gasofa-barata");
        await _guest.Matches.JoinOnlineAsync(created.Code!, guestBand.Id);
        Assert.Equal("gasofa-barata", _guest.Matches.Current!.MissionId);

        await _guest.Matches.SetMissionAsync("punkalabazas");
        Assert.Equal("punkalabazas", _host.Matches.Current!.MissionId);

        await _host.Matches.SetMissionAsync(null);
        Assert.Null(_guest.Matches.Current.MissionId);
    }

    [Fact]
    public async Task On_joining_the_hosts_mission_wins_but_the_guests_fills_a_gap()
    {
        var hostBand = await _host.AddBandAsync("Los Oxidados", "Morro");
        var guestBand = await _guest.AddBandAsync("Las Ratas", "Roedora");
        var created = await _host.Matches.CreateOnlineAsync(hostBand.Id);
        await _host.Matches.SetStartingMissionAsync("gasofa-barata");
        await _guest.Matches.JoinOnlineAsync(created.Code!, guestBand.Id);
        await _guest.Matches.SetStartingMissionAsync("punkalabazas");
        Assert.Equal("gasofa-barata", _guest.Matches.Current!.MissionId);
        Assert.Equal("gasofa-barata", _host.Matches.Current!.MissionId);

        var other = new Device(_server);
        var third = new Device(_server);
        var a = await other.AddBandAsync("Los Mutis", "Bulto");
        var b = await third.AddBandAsync("Las Hienas", "Risas");
        var second = await other.Matches.CreateOnlineAsync(a.Id);
        await third.Matches.JoinOnlineAsync(second.Code!, b.Id);
        await third.Matches.SetStartingMissionAsync("punkalabazas");
        Assert.Equal("punkalabazas", other.Matches.Current!.MissionId);
    }

    [Fact]
    public async Task Concurrent_mission_changes_settle_on_the_hosts()
    {
        await StartOnlineAsync();

        await _guest.Relay.DropAsync();
        await _host.Matches.SetMissionAsync("gasofa-barata");
        await _guest.Matches.SetMissionAsync("punkalabazas");
        await _guest.Matches.ReconnectAsync();

        Assert.Equal("gasofa-barata", _host.Matches.Current!.MissionId);
        Assert.Equal("gasofa-barata", _guest.Matches.Current!.MissionId);
    }

    [Fact]
    public async Task An_unknown_mission_from_the_rival_is_ignored()
    {
        await StartOnlineAsync();
        await _host.Matches.SetMissionAsync("gasofa-barata");

        await _guest.Relay.DeliverAsync("""{"type":"mission","mission":"inventada","ms":50}""");

        Assert.Equal("gasofa-barata", _guest.Matches.Current!.MissionId);
    }

    [Fact]
    public async Task Creature_wounds_are_saved_capped_and_cleared_at_zero()
    {
        var own = await _host.AddBandAsync("Los Oxidados", "Morro");
        var rival = await _host.AddBandAsync("Las Ratas", "Roedora");
        var match = await _host.Matches.StartLocalAsync(own.Id, rival.Id);

        await _host.Matches.SetCreatureWoundsAsync("semillas-espaciales/semilla/1", 2);
        await _host.Matches.SetCreatureWoundsAsync("semillas-espaciales/chuchulo/1", 9999);
        Assert.Equal(2, (await _host.Store.GetAsync(match.Id))!.CreatureWounds["semillas-espaciales/semilla/1"]);
        Assert.Equal(ActiveMatch.MaxCount, _host.Matches.Current!.CreatureWounds["semillas-espaciales/chuchulo/1"]);

        await _host.Matches.SetCreatureWoundsAsync("semillas-espaciales/semilla/1", 0);
        Assert.False(_host.Matches.Current!.CreatureWounds.ContainsKey("semillas-espaciales/semilla/1"));
    }

    [Fact]
    public async Task Map_photos_and_notes_are_saved_with_the_match_and_deleted_with_it()
    {
        var own = await _host.AddBandAsync("Los Oxidados", "Morro");
        var rival = await _host.AddBandAsync("Las Ratas", "Roedora");
        var match = await _host.Matches.StartLocalAsync(own.Id, rival.Id);
        await _host.Matches.SetRoundAsync(2);

        await _host.Matches.SetMapAsync(MatchMap.FromQuery("codigo=k7q2xm&mesa=90x90&despliegue=v&terreno=ruina-2&otra=x"));
        await _host.Matches.SetNotesAsync("Morro tiene el bidón.  ");
        var key = await _host.Matches.AddPhotoAsync([1, 2, 3]);

        var saved = (await _host.Store.GetAsync(match.Id))!;
        Assert.Equal("K7Q2XM", saved.Map!.Code);
        Assert.Equal("mapa?codigo=K7Q2XM&mesa=90x90&despliegue=v&terreno=ruina-2", saved.Map.Link);
        Assert.Equal("Morro tiene el bidón.", saved.Notes);
        var photo = Assert.Single(saved.Photos);
        Assert.Equal(key, photo.Key);
        Assert.Equal(2, photo.Round);
        Assert.NotNull(await _host.Photos.GetAsync(key));

        await _host.Matches.PauseAsync();
        await _host.Matches.DeleteAsync(match.Id);

        Assert.Empty(await _host.Matches.GetSavedAsync());
        Assert.Null(await _host.Photos.GetAsync(key));
    }

    [Fact]
    public async Task A_match_holds_a_limited_number_of_photos()
    {
        var own = await _host.AddBandAsync("Los Oxidados", "Morro");
        var rival = await _host.AddBandAsync("Las Ratas", "Roedora");
        await _host.Matches.StartLocalAsync(own.Id, rival.Id);

        for (var i = 0; i < ActiveMatch.MaxPhotos; i++)
        {
            await _host.Matches.AddPhotoAsync([1]);
        }

        await Assert.ThrowsAsync<MatchException>(() => _host.Matches.AddPhotoAsync([1]));

        var first = _host.Matches.Current!.Photos[0].Key;
        await _host.Matches.RemovePhotoAsync(first);
        Assert.Equal(ActiveMatch.MaxPhotos - 1, _host.Matches.Current.Photos.Count);
        Assert.Null(await _host.Photos.GetAsync(first));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("mesa=90x90")]
    [InlineData("codigo=")]
    public void A_map_needs_a_code(string? query) => Assert.Null(MatchMap.FromQuery(query));

    [Fact]
    public void A_dictated_code_alone_is_a_map()
    {
        var map = MatchMap.FromCode(" k7q2-xm ")!;
        Assert.Equal("K7Q2XM", map.Code);
        Assert.Equal("mapa?codigo=K7Q2XM", map.Link);
    }

    [Fact]
    public async Task Resuming_an_online_match_reconnects_and_catches_up()
    {
        await StartOnlineAsync();
        var online = _guest.Matches.Current!;
        var local = await _guest.AddBandAsync("Los Mutis", "Bulto");
        var other = await _guest.AddBandAsync("Las Hienas", "Risas");
        await _guest.Matches.StartLocalAsync(local.Id, other.Id);
        Assert.Equal(RelayStatus.Offline, _guest.Matches.Connection);

        await _host.Matches.SetRoundAsync(4);
        await _guest.Matches.ResumeAsync(online.Id);

        Assert.Equal(RelayStatus.Online, _guest.Matches.Connection);
        Assert.Equal(4, _guest.Matches.Current!.Round);
    }

    [Theory]
    [InlineData(9223372036854775807)]
    [InlineData(ActiveMatch.MaxRoundStamp + 1)]
    public async Task A_rival_cannot_freeze_the_round_with_a_huge_stamp(long stamp)
    {
        await StartOnlineAsync();

        await _host.Relay.DeliverAsync($$"""{"type":"round","round":2,"stamp":{{stamp}}}""");
        Assert.Equal(1, _host.Matches.Current!.Round);

        await _host.Matches.SetRoundAsync(3);
        Assert.Equal(3, _guest.Matches.Current!.Round);
    }

    [Fact]
    public async Task The_rival_gets_official_and_own_photos_but_not_the_ammo()
    {
        var official = Rules.Book.Minis.First(m => m.Image.Length > 0).Image;
        var hostBand = await _host.AddBandAsync("Los Oxidados", "Morro", "Chispas", "Bulto");
        var jpeg = Jpeg(3000);
        hostBand.Members[0].Photo = PhotoRef.Official(official);
        hostBand.Members[2].Photo = PhotoRef.Stored(await _host.Photos.SaveAsync(jpeg, "image/jpeg"));
        await _host.Bands.SaveAsync(hostBand);
        var guestBand = await _guest.AddBandAsync("Las Ratas", "Roedora");

        var created = await _host.Matches.CreateOnlineAsync(hostBand.Id);
        await _guest.Matches.JoinOnlineAsync(created.Code!, guestBand.Id);

        var copy = await _guest.Bands.GetAsync(_guest.Matches.Current!.RivalBandId!.Value);
        Assert.Equal(PhotoRef.Official(official), copy!.Members[0].Photo);
        Assert.Null(copy.Members[1].Photo);
        Assert.Equal(PhotoSource.Stored, copy.Members[2].Photo!.Source);
        Assert.Equal(jpeg, (await _guest.Photos.GetAsync(copy.Members[2].Photo!.Key))!.Data);
        Assert.All(copy.Members, m => Assert.Equal(0, m.Ammo));
        Assert.Equal(2, _guest.Matches.RivalPhotosReceived);
    }

    [Fact]
    public async Task Photos_are_not_sent_again_after_reconnecting()
    {
        var hostBand = await _host.AddBandAsync("Los Oxidados", "Morro");
        hostBand.Members[0].Photo = PhotoRef.Stored(await _host.Photos.SaveAsync(Jpeg(100), "image/jpeg"));
        await _host.Bands.SaveAsync(hostBand);
        var guestBand = await _guest.AddBandAsync("Las Ratas", "Roedora");
        var created = await _host.Matches.CreateOnlineAsync(hostBand.Id);
        await _guest.Matches.JoinOnlineAsync(created.Code!, guestBand.Id);
        Assert.Equal(1, _guest.Matches.RivalPhotosReceived);

        await _guest.Relay.DropAsync();
        await _guest.Matches.ReconnectAsync();

        Assert.Equal(RelayStatus.Online, _guest.Matches.Connection);
        Assert.Equal(1, _guest.Matches.RivalPhotosReceived);
    }

    [Fact]
    public async Task A_photo_too_big_for_the_relay_is_left_out()
    {
        var hostBand = await _host.AddBandAsync("Los Oxidados", "Morro");
        hostBand.Members[0].Photo = PhotoRef.Stored(await _host.Photos.SaveAsync(Jpeg(RelayProtocol.MaxMessageBytes), "image/jpeg"));
        await _host.Bands.SaveAsync(hostBand);

        await StartOnlineAsync(hostBand);

        var copy = await _guest.Bands.GetAsync(_guest.Matches.Current!.RivalBandId!.Value);
        Assert.Null(copy!.Members[0].Photo);
    }

    [Theory]
    [InlineData("""{"type":"photo","i":0,"url":"https://espia.example/pixel.gif"}""")]
    [InlineData("""{"type":"photo","i":0,"img":"PHN2ZyBvbmxvYWQ9YWxlcnQoMSk+","mime":"image/svg+xml"}""")]
    [InlineData("""{"type":"photo","i":0,"img":"PHN2ZyBvbmxvYWQ9YWxlcnQoMSk+","mime":"image/jpeg"}""")]
    [InlineData("""{"type":"photo","i":0,"img":"no es base64","mime":"image/jpeg"}""")]
    [InlineData("""{"type":"photo","i":7,"url":"x"}""")]
    [InlineData("""{"type":"photo","i":-1,"url":"x"}""")]
    public async Task A_rival_cannot_slip_in_a_fake_photo(string message)
    {
        await StartOnlineAsync();

        await _host.Relay.DeliverAsync(message);

        var copy = await _host.Bands.GetAsync(_host.Matches.Current!.RivalBandId!.Value);
        Assert.Null(copy!.Members[0].Photo);
        Assert.Equal(0, _host.Matches.RivalPhotosReceived);
    }

    [Fact]
    public void A_photo_message_brings_one_thing_at_a_time()
    {
        Assert.NotNull(MatchMessage.TryParse("""{"type":"photo","need":[0,3]}"""));
        Assert.NotNull(MatchMessage.TryParse("""{"type":"photo","i":2,"url":"https://x"}"""));
        Assert.Null(MatchMessage.TryParse("""{"type":"photo","need":[0],"i":0,"url":"https://x"}"""));
        Assert.Null(MatchMessage.TryParse("""{"type":"photo","i":0,"url":"https://x","img":"AA==","mime":"image/jpeg"}"""));
        Assert.Null(MatchMessage.TryParse("""{"type":"photo","need":[60]}"""));
        Assert.Null(MatchMessage.TryParse("""{"type":"photo","i":0,"img":"AA=="}"""));
    }

    [Fact]
    public async Task An_expired_match_is_resumed_with_a_new_code()
    {
        await StartOnlineAsync();
        await _host.Matches.SetMemberAsync(MatchSide.Own, 1, down: true);
        await _host.Matches.SetScoreAsync(MatchSide.Own, 3);
        await _guest.Matches.SetRoundAsync(3);
        await ExpireAsync();

        var reopened = await _guest.Matches.ReopenOnlineAsync();
        Assert.Equal(MatchMode.Host, reopened.Mode);
        Assert.False(reopened.ClosedByRival);
        Assert.True(reopened.WaitingRejoin);

        await _host.Matches.RejoinOnlineAsync(reopened.Code!);

        var atHost = _host.Matches.Current!;
        var atGuest = _guest.Matches.Current!;
        Assert.Equal(MatchMode.Guest, atHost.Mode);
        Assert.False(atHost.WaitingRejoin);
        Assert.False(atGuest.WaitingRejoin);
        Assert.Equal(3, atHost.Round);
        Assert.True(atGuest.Rival[1].Down);
        Assert.Equal(3, atGuest.RivalScore);

        // Seguimos jugando con la sala nueva.
        await _host.Matches.SetMemberAsync(MatchSide.Own, 0, down: true);
        Assert.True(_guest.Matches.Current!.Rival[0].Down);
    }

    [Fact]
    public async Task When_copies_differ_each_phone_rules_its_own_band()
    {
        await StartOnlineAsync();
        await ExpireAsync();

        // Cada uno toca lo suyo sin conexión: el otro tiene una copia vieja.
        await _host.Matches.SetMemberAsync(MatchSide.Own, 0, down: true);
        await _host.Matches.SetScoreAsync(MatchSide.Own, 2);
        await _guest.Matches.SetMemberAsync(MatchSide.Own, 0, down: true);
        await _guest.Matches.SetRoundAsync(4);

        var reopened = await _host.Matches.ReopenOnlineAsync();
        await _guest.Matches.RejoinOnlineAsync(reopened.Code!);

        Assert.True(_guest.Matches.Current!.Rival[0].Down);
        Assert.Equal(2, _guest.Matches.Current.RivalScore);
        Assert.True(_host.Matches.Current!.Rival[0].Down);
        Assert.Equal(4, _host.Matches.Current.Round);
        Assert.Equal(4, _guest.Matches.Current.Round);
    }

    [Fact]
    public async Task A_resumed_match_keeps_infiltrated_minis_hidden()
    {
        await StartOnlineAsync();
        await _host.Matches.SetMemberAsync(MatchSide.Own, 1, hidden: true);
        await ExpireAsync();

        var reopened = await _host.Matches.ReopenOnlineAsync();
        await _guest.Matches.RejoinOnlineAsync(reopened.Code!);

        Assert.True(_guest.Matches.Current!.Rival[1].Hidden);
        Assert.True(_host.Matches.Current!.Own[1].Hidden);
    }

    [Fact]
    public async Task A_rival_without_a_copy_can_come_back_with_the_same_band()
    {
        var hostBand = await _host.AddBandAsync("Los Oxidados", "Morro", "Chispas");
        var guestBand = await _guest.AddBandAsync("Las Ratas", "Roedora");
        var created = await _host.Matches.CreateOnlineAsync(hostBand.Id);
        await _guest.Matches.JoinOnlineAsync(created.Code!, guestBand.Id);
        await _host.Matches.SetMemberAsync(MatchSide.Own, 0, down: true);
        await _host.Matches.SetRoundAsync(2);
        await ExpireAsync();
        await _guest.Matches.DeleteAsync(_guest.Matches.Current!.Id);

        var reopened = await _host.Matches.ReopenOnlineAsync();
        await _guest.Matches.JoinOnlineAsync(reopened.Code!, guestBand.Id);

        Assert.False(_host.Matches.Current!.WaitingRejoin);
        Assert.Equal(2, _guest.Matches.Current!.Round);
        Assert.True(_guest.Matches.Current.Rival[0].Down);
    }

    [Fact]
    public async Task A_code_from_another_match_is_turned_away()
    {
        await StartOnlineAsync();
        await ExpireAsync();
        var stranger = new Device(_server);
        var strangerBand = await stranger.AddBandAsync("Los Otros", "Fulano");

        var reopened = await _host.Matches.ReopenOnlineAsync();
        await stranger.Matches.JoinOnlineAsync(reopened.Code!, strangerBand.Id);

        Assert.True(_host.Matches.WrongRival);
        Assert.True(_host.Matches.Current!.ClosedByRival);
        Assert.Equal("Las Ratas", _host.Matches.Current.RivalBandName);
        Assert.True(stranger.Matches.Current!.ClosedByRival);
    }

    [Fact]
    public async Task Rejoining_with_a_code_of_another_match_warns_the_guest()
    {
        await StartOnlineAsync();
        await ExpireAsync();
        var stranger = new Device(_server);
        var strangerBand = await stranger.AddBandAsync("Los Otros", "Fulano");
        var other = await stranger.Matches.CreateOnlineAsync(strangerBand.Id);

        await _guest.Matches.RejoinOnlineAsync(other.Code!);

        Assert.True(_guest.Matches.WrongRival);
        Assert.True(_guest.Matches.Current!.ClosedByRival);
        Assert.Equal("Los Oxidados", _guest.Matches.Current.RivalBandName);
    }

    [Fact]
    public async Task A_match_closed_on_purpose_can_be_resumed_again_and_again()
    {
        await StartOnlineAsync();
        await _guest.Matches.SetRoundAsync(2);

        for (var i = 0; i < 2; i++)
        {
            await _host.Relay.LeaveAsync(_host.Matches.Current!.Ticket!);
            await _host.Matches.ReconnectAsync();
            var reopened = await _guest.Matches.ReopenOnlineAsync();
            await _host.Matches.RejoinOnlineAsync(reopened.Code!);
            Assert.False(_host.Matches.Current!.ClosedByRival);
            Assert.Equal(2, _host.Matches.Current.Round);
        }
    }

    [Fact]
    public async Task Only_a_closed_online_match_can_be_reopened()
    {
        await StartOnlineAsync();

        await Assert.ThrowsAsync<MatchException>(() => _host.Matches.ReopenOnlineAsync());
        await Assert.ThrowsAsync<MatchException>(() => _host.Matches.RejoinOnlineAsync("ABCDEF"));
    }

    /// <summary>La sala caduca en el relé: los dos se enteran al intentar mandar algo.</summary>
    private async Task ExpireAsync()
    {
        _server.Remove(_host.Matches.Current!.Code!);
        await _host.Matches.ReconnectAsync();
        await _guest.Matches.ReconnectAsync();
        Assert.True(_host.Matches.Current!.ClosedByRival);
        Assert.True(_guest.Matches.Current!.ClosedByRival);
    }

    /// <summary>Bytes que pasan por JPEG (empiezan con su firma), del tamaño pedido.</summary>
    private static byte[] Jpeg(int length)
    {
        var data = new byte[length];
        new Random(length).NextBytes(data);
        data[0] = 0xFF;
        data[1] = 0xD8;
        data[2] = 0xFF;
        return data;
    }

    private async Task StartOnlineAsync(Band hostBand)
    {
        var guestBand = await _guest.AddBandAsync("Las Ratas", "Roedora");
        var created = await _host.Matches.CreateOnlineAsync(hostBand.Id);
        await _guest.Matches.JoinOnlineAsync(created.Code!, guestBand.Id);
    }

    private async Task StartOnlineAsync()
    {
        var hostBand = await _host.AddBandAsync("Los Oxidados", "Morro", "Chispas");
        var guestBand = await _guest.AddBandAsync("Las Ratas", "Roedora");
        var created = await _host.Matches.CreateOnlineAsync(hostBand.Id);
        await _guest.Matches.JoinOnlineAsync(created.Code!, guestBand.Id);
    }

    /// <summary>Un móvil: sus bandas, su partida guardada y su conexión con el relé.</summary>
    private sealed class Device
    {
        public Device(FakeRelayServer server)
        {
            Exchange = new BandExchangeService(Bands, Photos, Rules);
            Relay = new FakeRelay(server);
            Matches = new MatchService(Store, Relay, Bands, Exchange, Photos, photoPace: TimeSpan.Zero);
        }

        public InMemoryBandRepository Bands { get; } = new();

        public InMemoryPhotoStore Photos { get; } = new();

        public InMemorySavedMatchStore Store { get; } = new();

        public BandExchangeService Exchange { get; }

        public FakeRelay Relay { get; }

        public MatchService Matches { get; }

        public async Task<Band> AddBandAsync(string name, params string[] members)
        {
            var band = new Band
            {
                Name = name,
                FactionId = "chatarreros",
                Members = members.Select(m => new Miniature { Name = m, Role = "Pandillero", Ammo = 5 }).ToList(),
            };
            await Bands.SaveAsync(band);
            return band;
        }
    }

    /// <summary>Relé en memoria: empareja jugadores por código y entrega los mensajes al momento.</summary>
    private sealed class FakeRelayServer
    {
        private readonly Dictionary<string, List<FakeRelay>> _matches = [];

        public int JoinAttempts { get; private set; }

        public RelayTicket Create(FakeRelay host)
        {
            var code = MatchCode.Generate();
            _matches[code] = [host];
            return new RelayTicket(code, Guid.NewGuid().ToString("N"), "llave-anfitrion", true, DateTimeOffset.UtcNow.AddHours(1));
        }

        public RelayTicket? Join(string code, FakeRelay guest)
        {
            JoinAttempts++;
            if (!_matches.TryGetValue(code, out var players) || players.Count != 1)
            {
                return null;
            }

            players.Add(guest);
            return new RelayTicket(code, Guid.NewGuid().ToString("N"), "llave-rival", false, DateTimeOffset.UtcNow.AddHours(1));
        }

        public bool Exists(string code) => _matches.ContainsKey(code);

        public FakeRelay? OpponentOf(string code, FakeRelay player) =>
            _matches.TryGetValue(code, out var players) ? players.FirstOrDefault(p => p != player) : null;

        public void Remove(string code) => _matches.Remove(code);
    }

    private sealed class FakeRelay(FakeRelayServer server) : IMatchRelay
    {
        private Func<string, Task>? _onMessage;
        private Func<RelayStatus, Task>? _onStatus;

        public bool IsConfigured => true;

        public bool Connected => _onMessage is not null;

        public Task<RelayTicket> CreateAsync(CancellationToken cancellationToken = default) => Task.FromResult(server.Create(this));

        public Task<RelayTicket?> JoinAsync(string code, CancellationToken cancellationToken = default) => Task.FromResult(server.Join(code, this));

        public async Task ConnectAsync(RelayTicket ticket, Func<string, Task> onMessage, Func<RelayStatus, Task> onStatus, CancellationToken cancellationToken = default)
        {
            if (!server.Exists(ticket.Code))
            {
                throw new RelayRejectedException();
            }

            _onMessage = onMessage;
            _onStatus = onStatus;
            await onStatus(RelayStatus.Online);
        }

        public async Task<bool> SendAsync(RelayTicket ticket, string message, CancellationToken cancellationToken = default)
        {
            if (!server.Exists(ticket.Code))
            {
                throw new RelayRejectedException();
            }

            if (server.OpponentOf(ticket.Code, this) is not { } opponent)
            {
                return false;
            }

            if (opponent.Connected)
            {
                await opponent.DeliverAsync(message);
            }

            return true;
        }

        public async Task LeaveAsync(RelayTicket ticket, CancellationToken cancellationToken = default)
        {
            var opponent = server.OpponentOf(ticket.Code, this);
            server.Remove(ticket.Code);
            if (opponent is { Connected: true })
            {
                await opponent.DeliverAsync("{\"type\":\"bye\"}");
            }
        }

        public Task DisconnectAsync()
        {
            Disconnect();
            return Task.CompletedTask;
        }

        public void Disconnect()
        {
            _onMessage = null;
            _onStatus = null;
        }

        /// <summary>Se corta la conexión (túnel, móvil en segundo plano...).</summary>
        public async Task DropAsync()
        {
            var onStatus = _onStatus;
            Disconnect();
            if (onStatus is not null)
            {
                await onStatus(RelayStatus.Offline);
            }
        }

        public Task DeliverAsync(string message) => _onMessage?.Invoke(message) ?? Task.CompletedTask;
    }
}
