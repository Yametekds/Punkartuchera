using Punkartuchera.Core.Campaigns;
using Punkartuchera.Core.Matches;
using Punkartuchera.Core.Missions;
using Punkartuchera.Core.Models;
using Punkartuchera.Core.Rules;
using Punkartuchera.Core.Sharing;
using Punkartuchera.Core.Storage;

namespace Punkartuchera.Core.Tests;

public sealed class CampaignServiceTests : IAsyncDisposable
{
    private static readonly RulebookCatalog Rules = new(RulebookLoader.LoadEmbedded());
    private static readonly byte[] Jpeg = [0xFF, 0xD8, 0xFF, 0xE0, 1, 2, 3];

    private readonly InMemoryBandRepository _bands = new();
    private readonly InMemoryPhotoStore _photos = new();
    private readonly InMemorySavedMatchStore _saved = new();
    private readonly InMemoryCampaignStore _store = new();
    private readonly MatchService _matches;
    private readonly CampaignService _campaigns;

    public CampaignServiceTests()
    {
        _matches = new MatchService(_saved, new DisabledMatchRelay(), _bands, new BandExchangeService(_bands, _photos, Rules), _photos);
        _campaigns = new CampaignService(_store, _bands, _photos, _matches, Rules);
    }

    private async Task<Band> AddBandAsync(string name, bool rival = false)
    {
        var band = new Band
        {
            Name = name,
            FactionId = "chatarreros",
            Ownership = rival ? BandOwnership.Rival : BandOwnership.Own,
            Members = [new Miniature { Name = "Morro", Role = "Pandillero" }],
        };
        await _bands.SaveAsync(band);
        return band;
    }

    private async Task PlayAsync(Campaign campaign, Guid rivalId, int own, int rival)
    {
        await _matches.StartLocalAsync(campaign.BandId, rivalId);
        await _campaigns.JoinCurrentAsync(campaign.Id);
        await _matches.SetScoreAsync(MatchSide.Own, own);
        await _matches.SetScoreAsync(MatchSide.Rival, rival);
        await _campaigns.SaveCurrentAsync();
    }

    [Fact]
    public async Task Creates_a_campaign_for_an_own_band()
    {
        var band = await AddBandAsync("Los Oxidados");

        var campaign = await _campaigns.CreateAsync("  Verano chungo ", band.Id, MissionCatalog.SummerCampaign);

        var stored = await _campaigns.GetAsync(campaign.Id);
        Assert.Equal("Verano chungo", stored!.Name);
        Assert.Equal("Los Oxidados", stored.BandName);
        Assert.Equal(MissionCatalog.SummerCampaign, stored.Minicampaign);
        Assert.Empty(stored.Matches);
    }

    [Fact]
    public async Task Rejects_bad_campaigns()
    {
        var own = await AddBandAsync("Los Oxidados");
        var rival = await AddBandAsync("Las Ratas", rival: true);

        await Assert.ThrowsAsync<CampaignException>(() => _campaigns.CreateAsync(" ", own.Id));
        await Assert.ThrowsAsync<CampaignException>(() => _campaigns.CreateAsync(new string('a', Campaign.MaxNameLength + 1), own.Id));
        await Assert.ThrowsAsync<CampaignException>(() => _campaigns.CreateAsync("X", rival.Id));
        await Assert.ThrowsAsync<CampaignException>(() => _campaigns.CreateAsync("X", Guid.NewGuid()));
        await Assert.ThrowsAsync<CampaignException>(() => _campaigns.CreateAsync("X", own.Id, "Inventada"));
    }

    [Fact]
    public async Task Finished_matches_are_kept_in_order_with_their_record()
    {
        var own = await AddBandAsync("Los Oxidados");
        var rival = await AddBandAsync("Las Ratas", rival: true);
        var campaign = await _campaigns.CreateAsync("Verano", own.Id);

        await _matches.StartLocalAsync(own.Id, rival.Id);
        await _campaigns.JoinCurrentAsync(campaign.Id);
        Assert.Equal(new MatchCampaign(campaign.Id, "Verano", 1), _matches.Current!.Campaign);
        await _matches.SetNotesAsync("Al Morro le quedó una cicatriz");
        var photo = await _matches.AddPhotoAsync(Jpeg);
        await _matches.SetScoreAsync(MatchSide.Own, 5);
        await _campaigns.SaveCurrentAsync();

        await PlayAsync(campaign, rival.Id, 1, 3);

        Assert.Null(_matches.Current);
        Assert.Empty(await _matches.GetSavedAsync());
        var stored = (await _campaigns.GetAsync(campaign.Id))!;
        Assert.Equal([1, 2], stored.Matches.Select(m => m.Campaign!.Number));
        Assert.Equal("Al Morro le quedó una cicatriz", stored.Matches[0].Notes);
        Assert.Equal(photo, stored.Matches[0].Photos.Single().Key);
        Assert.NotNull(await _photos.GetAsync(photo));
        Assert.Equal((1, 1, 0), (stored.Wins, stored.Losses, stored.Draws));
    }

    [Fact]
    public async Task Minicampaign_suggests_the_next_mission_in_order()
    {
        var own = await AddBandAsync("Los Oxidados");
        var rival = await AddBandAsync("Las Ratas", rival: true);
        var campaign = await _campaigns.CreateAsync("Verano", own.Id, MissionCatalog.SummerCampaign);
        var steps = MissionCatalog.All.Where(m => m.Campaign == MissionCatalog.SummerCampaign).OrderBy(m => m.CampaignStep).ToList();

        Assert.Equal(steps[0].Id, CampaignService.NextMissionId(campaign));
        for (var i = 0; i < steps.Count; i++)
        {
            await PlayAsync(campaign, rival.Id, 1, 0);
        }

        var stored = (await _campaigns.GetAsync(campaign.Id))!;
        Assert.Null(CampaignService.NextMissionId(stored));
        stored.Matches.RemoveAt(stored.Matches.Count - 1);
        Assert.Equal(steps[^1].Id, CampaignService.NextMissionId(stored));
        Assert.Null(CampaignService.NextMissionId(new Campaign()));
    }

    [Fact]
    public async Task Deleting_a_campaign_deletes_its_matches_and_photos()
    {
        var own = await AddBandAsync("Los Oxidados");
        var rival = await AddBandAsync("Las Ratas", rival: true);
        var campaign = await _campaigns.CreateAsync("Verano", own.Id);
        await _matches.StartLocalAsync(own.Id, rival.Id);
        await _campaigns.JoinCurrentAsync(campaign.Id);
        var photo = await _matches.AddPhotoAsync(Jpeg);
        await _campaigns.SaveCurrentAsync();

        await _campaigns.DeleteAsync(campaign.Id);

        Assert.Null(await _campaigns.GetAsync(campaign.Id));
        Assert.Null(await _photos.GetAsync(photo));
    }

    [Fact]
    public async Task Match_stays_loose_if_its_campaign_is_gone()
    {
        var own = await AddBandAsync("Los Oxidados");
        var rival = await AddBandAsync("Las Ratas", rival: true);
        var campaign = await _campaigns.CreateAsync("Verano", own.Id);
        await _matches.StartLocalAsync(own.Id, rival.Id);
        await _campaigns.JoinCurrentAsync(campaign.Id);
        await _campaigns.DeleteAsync(campaign.Id);

        await Assert.ThrowsAsync<CampaignException>(() => _campaigns.SaveCurrentAsync());

        Assert.NotNull(_matches.Current);
        Assert.Null(_matches.Current!.Campaign);
    }

    [Fact]
    public async Task Campaign_name_survives_deleting_the_band()
    {
        var own = await AddBandAsync("Los Oxidados");
        var campaign = await _campaigns.CreateAsync("Verano", own.Id);

        await _bands.DeleteAsync(own.Id);

        Assert.Equal("Los Oxidados", (await _campaigns.GetAsync(campaign.Id))!.BandName);
    }

    [Fact]
    public async Task A_minicampaign_becomes_its_steps_in_order()
    {
        var own = await AddBandAsync("Los Oxidados");

        var campaign = await _campaigns.CreateAsync("Verano", own.Id, MissionCatalog.SummerCampaign);

        var expected = MissionCatalog.All.Where(m => m.Campaign == MissionCatalog.SummerCampaign).OrderBy(m => m.CampaignStep).Select(m => m.Id);
        Assert.Equal(expected, campaign.Steps.Select(s => s.MissionId));
    }

    [Fact]
    public async Task Saving_keeps_played_matches_and_drops_unused_photos()
    {
        var own = await AddBandAsync("Los Oxidados");
        var rival = await AddBandAsync("Las Ratas", rival: true);
        var campaign = await _campaigns.CreateAsync("Liga", own.Id);
        await PlayAsync(campaign, rival.Id, 2, 1);
        var cover = await _photos.SaveAsync(Jpeg, "image/jpeg");
        var stepPhoto = await _photos.SaveAsync(Jpeg, "image/jpeg");

        var edited = (await _campaigns.GetAsync(campaign.Id))!;
        edited.Matches = [];
        edited.Description = "  Un verano de mierda  ";
        edited.Cover = PhotoRef.Stored(cover);
        var bicho = new CampaignProfile { Kind = CampaignProfileKind.Creature, Name = "Rata gigante", Count = 99, Stats = new() { ["d"] = 4, ["inventado"] = 9 } };
        edited.Profiles.Add(bicho);
        edited.Steps.Add(new CampaignStep { Title = "La alcantarilla", Text = "Bajad a por ellas", Photo = PhotoRef.Stored(stepPhoto), HiddenProfiles = [bicho.Id, Guid.NewGuid()] });
        await _campaigns.SaveAsync(edited);

        var stored = (await _campaigns.GetAsync(campaign.Id))!;
        Assert.Single(stored.Matches);
        Assert.Equal("Un verano de mierda", stored.Description);
        Assert.Equal(CampaignProfile.MaxCount, stored.Profiles.Single().Count);
        Assert.Equal(new Dictionary<string, int> { ["d"] = 4 }, stored.Profiles.Single().Stats);
        Assert.Equal([bicho.Id], stored.Steps.Single().HiddenProfiles);
        Assert.Empty(stored.ProfilesFor(1));
        Assert.Single(stored.ProfilesFor(2));

        stored.Cover = null;
        await _campaigns.SaveAsync(stored);
        Assert.Null(await _photos.GetAsync(cover));
        Assert.NotNull(await _photos.GetAsync(stepPhoto));
    }

    [Fact]
    public async Task A_handwritten_step_needs_a_title()
    {
        var own = await AddBandAsync("Los Oxidados");
        var campaign = await _campaigns.CreateAsync("Liga", own.Id);
        campaign.Steps.Add(new CampaignStep { Text = "Sin título" });

        await Assert.ThrowsAsync<CampaignException>(() => _campaigns.SaveAsync(campaign));
    }

    [Fact]
    public async Task Mission_creatures_take_their_name_from_the_mission()
    {
        var own = await AddBandAsync("Los Oxidados");
        var campaign = await _campaigns.CreateAsync("Liga", own.Id);
        var (mission, creature) = CampaignService.MissionCreatures().First();
        campaign.Profiles.Add(new CampaignProfile { Kind = CampaignProfileKind.Mission, MissionId = mission.Id, CreatureId = creature.Id, Name = "Trucado" });
        campaign.Profiles.Add(new CampaignProfile { Kind = CampaignProfileKind.Mission, MissionId = mission.Id, CreatureId = "no-existe" });

        await _campaigns.SaveAsync(campaign);

        Assert.Equal([creature.Name], (await _campaigns.GetAsync(campaign.Id))!.Profiles.Select(p => p.Name));
    }

    public ValueTask DisposeAsync() => _matches.DisposeAsync();
}
