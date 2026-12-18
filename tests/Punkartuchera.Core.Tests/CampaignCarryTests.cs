using Punkartuchera.Core.Backup;
using Punkartuchera.Core.Campaigns;
using Punkartuchera.Core.Matches;
using Punkartuchera.Core.Missions;
using Punkartuchera.Core.Models;
using Punkartuchera.Core.Rules;
using Punkartuchera.Core.Sharing;
using Punkartuchera.Core.Storage;
using Punkartuchera.Core.Users;

namespace Punkartuchera.Core.Tests;

public sealed class CampaignCarryTests : IAsyncDisposable
{
    private static readonly RulebookCatalog Rules = new(RulebookLoader.LoadEmbedded());
    private static readonly byte[] Jpeg = [0xFF, 0xD8, 0xFF, 0xE0, 1, 2, 3];

    private readonly InMemoryBandRepository _bands = new();
    private readonly InMemoryPhotoStore _photos = new();
    private readonly InMemorySavedMatchStore _saved = new();
    private readonly InMemoryCampaignStore _store = new();
    private readonly MatchService _matches;
    private readonly CampaignService _campaigns;

    public CampaignCarryTests()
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
            Members = [new Miniature { Name = "Morro", Role = "Pandillero", Gear = [new Equipment { Name = "Pistola" }], Ammo = 3 }],
        };
        await _bands.SaveAsync(band);
        return band;
    }

    private async Task<Campaign> CampaignAsync(bool persistence = true, bool injuries = false)
    {
        var own = await AddBandAsync("Los Oxidados");
        var campaign = await _campaigns.CreateAsync("Verano", own.Id);
        campaign.Persistence = persistence;
        campaign.SeriousInjuries = injuries;
        return await _campaigns.SaveAsync(campaign);
    }

    private async Task StartAsync(Campaign campaign, Guid rivalId)
    {
        await _matches.StartLocalAsync(campaign.BandId, rivalId);
        await _campaigns.JoinCurrentAsync(campaign.Id);
    }

    [Fact]
    public async Task The_summer_minicampaign_comes_with_its_persistence_rule()
    {
        var own = await AddBandAsync("Los Oxidados");

        var campaign = await _campaigns.CreateAsync("Verano", own.Id, MissionCatalog.SummerCampaign);

        Assert.True(campaign.Persistence);
        Assert.False(campaign.SeriousInjuries);
        Assert.Contains("Persistencia", campaign.Rules.Single().Text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task What_a_mini_gets_in_a_match_carries_over_to_the_next()
    {
        var campaign = await CampaignAsync();
        var rival = await AddBandAsync("Las Ratas", rival: true);

        await StartAsync(campaign, rival.Id);
        var heat = new MemberCarry { Stats = new() { ["ag"] = -1, ["p"] = -1 }, States = ["Golpe de calor"], Items = [new CarryItem { Name = "Polo de uranio", Count = 2 }] };
        await _matches.SetCarryAsync(MatchSide.Own, 0, heat);
        await _matches.SetCarryAsync(MatchSide.Rival, 0, new MemberCarry { States = ["Empapado"] });
        await _campaigns.SaveCurrentAsync();

        await StartAsync(campaign, rival.Id);
        var own = _matches.Current!.CarryOf(MatchSide.Own, 0)!;
        Assert.Equal((-1, -1), (own.StatDelta("ag"), own.StatDelta("p")));
        Assert.Equal(("Polo de uranio", 2), (own.Items.Single().Name, own.Items.Single().Count));
        Assert.Equal(["Golpe de calor"], own.States);
        Assert.Equal(["Empapado"], _matches.Current.CarryOf(MatchSide.Rival, 0)!.States);
    }

    [Fact]
    public async Task A_different_rival_starts_clean_and_the_old_one_keeps_its_carry()
    {
        var campaign = await CampaignAsync();
        var rats = await AddBandAsync("Las Ratas", rival: true);
        var others = await AddBandAsync("Los Otros", rival: true);

        await StartAsync(campaign, rats.Id);
        await _matches.SetCarryAsync(MatchSide.Rival, 0, new MemberCarry { States = ["Empapado"] });
        await _campaigns.SaveCurrentAsync();

        await StartAsync(campaign, others.Id);
        Assert.Null(_matches.Current!.CarryOf(MatchSide.Rival, 0));
        await _campaigns.SaveCurrentAsync();

        await StartAsync(campaign, rats.Id);
        Assert.Equal(["Empapado"], _matches.Current!.CarryOf(MatchSide.Rival, 0)!.States);
    }

    [Fact]
    public async Task Clearing_a_carry_in_the_match_clears_it_for_good()
    {
        var campaign = await CampaignAsync();
        var rival = await AddBandAsync("Las Ratas", rival: true);
        await StartAsync(campaign, rival.Id);
        await _matches.SetCarryAsync(MatchSide.Own, 0, new MemberCarry { States = ["Golpe de calor"] });
        await _campaigns.SaveCurrentAsync();

        await StartAsync(campaign, rival.Id);
        await _matches.SetCarryAsync(MatchSide.Own, 0, new MemberCarry());
        var stored = await _campaigns.SaveCurrentAsync();

        Assert.Empty(stored.Carry);
    }

    [Fact]
    public async Task Without_persistence_nothing_is_carried()
    {
        var campaign = await CampaignAsync(persistence: false);
        var rival = await AddBandAsync("Las Ratas", rival: true);
        await StartAsync(campaign, rival.Id);
        await _matches.SetCarryAsync(MatchSide.Own, 0, new MemberCarry { States = ["Golpe de calor"] });

        var stored = await _campaigns.SaveCurrentAsync();

        Assert.Empty(stored.Carry);
    }

    [Theory]
    [InlineData(1, "ag")]
    [InlineData(5, "d")]
    [InlineData(7, "a")]
    public async Task A_serious_injury_takes_one_from_its_attribute(int roll, string stat)
    {
        var campaign = await CampaignAsync(persistence: false, injuries: true);
        var rival = await AddBandAsync("Las Ratas", rival: true);
        await StartAsync(campaign, rival.Id);
        await _matches.SetMemberAsync(MatchSide.Own, 0, down: true);

        var rolls = CampaignService.RollInjuries(_matches.Current!, new Random(1));
        var injury = rolls.Single() with { Injury = SeriousInjuries.Of(roll) };
        var stored = await _campaigns.SaveCurrentAsync([injury]);

        var carry = stored.CarryOf(campaign.BandId, stored.Carry.Single().MemberId)!;
        Assert.Equal(-1, carry.StatDelta(stat));
        Assert.Single(carry.Injuries);
    }

    [Fact]
    public async Task Only_downed_minis_roll_for_injuries()
    {
        var campaign = await CampaignAsync(injuries: true);
        var rival = await AddBandAsync("Las Ratas", rival: true);
        await StartAsync(campaign, rival.Id);
        await _matches.SetMemberAsync(MatchSide.Rival, 0, down: true);

        var rolls = CampaignService.RollInjuries(_matches.Current!, new Random(3));

        Assert.Equal((MatchSide.Rival, 0), (rolls.Single().Side, rolls.Single().Index));
        Assert.InRange(rolls.Single().Injury.Roll, 1, 10);
    }

    [Fact]
    public async Task A_dead_mini_starts_the_next_match_down_and_never_rolls_again()
    {
        var campaign = await CampaignAsync(persistence: false, injuries: true);
        var rival = await AddBandAsync("Las Ratas", rival: true);
        await StartAsync(campaign, rival.Id);
        await _matches.SetMemberAsync(MatchSide.Own, 0, down: true);
        var death = CampaignService.RollInjuries(_matches.Current!, new Random(1)).Single() with { Injury = SeriousInjuries.Of(10) };
        await _campaigns.SaveCurrentAsync([death]);

        await StartAsync(campaign, rival.Id);

        Assert.True(_matches.Current!.Own[0].Down);
        Assert.True(_matches.Current.CarryOf(MatchSide.Own, 0)!.Dead);
        Assert.Empty(CampaignService.RollInjuries(_matches.Current, new Random(1)));
    }

    [Fact]
    public void Injury_table_has_ten_entries_and_the_nail_slows_down()
    {
        Assert.Equal(Enumerable.Range(1, 10), SeriousInjuries.Table.Select(i => i.Roll));
        var carry = new MemberCarry();

        SeriousInjuries.Apply(carry, SeriousInjuries.Of(8));
        SeriousInjuries.Apply(carry, SeriousInjuries.Of(9), "Pistola");
        SeriousInjuries.Apply(carry, SeriousInjuries.Of(9), SeriousInjuries.Ammo);

        Assert.Equal(SeriousInjuries.NailMovement, carry.Movement);
        Assert.Equal(["Pistola"], carry.LostGear);
        Assert.True(carry.LostAmmo);
        Assert.Equal(3, carry.Injuries.Count);
    }

    [Fact]
    public void Losing_bullets_is_only_offered_to_minis_with_bullets()
    {
        var armed = new Miniature { Ammo = 2, Gear = [new Equipment { Name = "Pistola" }, new Equipment { Name = "Cuchillo" }] };
        var empty = new Miniature { Ammo = 0, Gear = [new Equipment { Name = "Pistola" }] };

        Assert.Equal([SeriousInjuries.Ammo, "Pistola", "Cuchillo"], SeriousInjuries.LossOptions(armed, null));
        Assert.Equal(["Pistola"], SeriousInjuries.LossOptions(empty, null));
        Assert.Equal(["Cuchillo"], SeriousInjuries.LossOptions(armed, new MemberCarry { LostAmmo = true, LostGear = ["Pistola"] }));
        Assert.Empty(SeriousInjuries.LossOptions(new Miniature(), null));

        var carry = new MemberCarry();
        SeriousInjuries.Apply(carry, SeriousInjuries.Of(9));
        Assert.False(carry.LostAmmo);
        Assert.Contains("nada que perder", carry.Injuries.Single(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Carry_can_be_edited_between_matches()
    {
        var campaign = await CampaignAsync();
        var memberId = (await _bands.GetAsync(campaign.BandId))!.Members[0].Id;

        var stored = await _campaigns.SaveCarryAsync(campaign.Id, campaign.BandId, memberId, "Morro", "Los Oxidados",
            new MemberCarry { Items = [new CarryItem { Name = "Polo de uranio", Count = 1 }] });
        Assert.Single(stored.Carry);

        stored = await _campaigns.SaveCarryAsync(campaign.Id, campaign.BandId, memberId, "Morro", "Los Oxidados", new MemberCarry());
        Assert.Empty(stored.Carry);
    }

    [Fact]
    public async Task Editing_the_campaign_keeps_the_carry()
    {
        var campaign = await CampaignAsync();
        var memberId = (await _bands.GetAsync(campaign.BandId))!.Members[0].Id;
        await _campaigns.SaveCarryAsync(campaign.Id, campaign.BandId, memberId, "Morro", "Los Oxidados", new MemberCarry { States = ["Golpe de calor"] });

        campaign.Carry = [];
        campaign.Rules = [CampaignBlock.OfText("Nada de llorar")];
        var stored = await _campaigns.SaveAsync(campaign);

        Assert.Single(stored.Carry);
        Assert.Equal("Nada de llorar", stored.Rules.Single().Text);
    }

    [Fact]
    public void Old_steps_turn_into_blocks_and_photos_are_capped()
    {
        var campaign = new Campaign
        {
            Name = "Vieja",
            Steps =
            [
                new CampaignStep { Title = "Paso viejo", Text = "Bajad", Photo = PhotoRef.Stored("k1") },
                new CampaignStep
                {
                    Title = "Con muchas fotos",
                    Blocks = [.. Enumerable.Range(0, 12).Select(i => CampaignBlock.OfPhoto(PhotoRef.Stored($"p{i}"))), CampaignBlock.OfText("  "), CampaignBlock.OfText("Fin")],
                },
            ],
        };

        CampaignSanitizer.Tidy(campaign, Rules);

        var old = campaign.Steps[0];
        Assert.Null(old.Text);
        Assert.Null(old.Photo);
        Assert.Equal(("Bajad", "k1"), (old.Blocks[0].Text, old.Blocks[1].Photo!.Key));
        var many = campaign.Steps[1];
        Assert.Equal(CampaignBlock.MaxPhotos, many.Blocks.Count(b => b.Photo is not null));
        Assert.Equal("Fin", many.Blocks[^1].Text);
    }

    [Fact]
    public async Task Carry_travels_only_with_progress_and_lands_on_the_mates_band()
    {
        var campaign = await CampaignAsync();
        var memberId = Guid.NewGuid();
        await _campaigns.SaveCarryAsync(campaign.Id, campaign.BandId, memberId, "Morro", "Los Oxidados", new MemberCarry { States = ["Golpe de calor"] });
        var exchange = new CampaignExchangeService(_store, _bands, _photos, Rules);

        var mateBands = new InMemoryBandRepository();
        var mateBand = new Band { Name = "Los del colega", FactionId = "chatarreros" };
        await mateBands.SaveAsync(mateBand);
        var mate = new CampaignExchangeService(new InMemoryCampaignStore(), mateBands, new InMemoryPhotoStore(), Rules);

        var without = await mate.ReadAsync(new MemoryStream((await exchange.ExportAsync(campaign.Id, withProgress: false)).Content));
        Assert.Empty(without.Campaign.Carry);

        var with = await mate.ReadAsync(new MemoryStream((await exchange.ExportAsync(campaign.Id, withProgress: true)).Content));
        var imported = await mate.ImportAsync(with, mateBand.Id);
        Assert.Equal(mateBand.Id, imported.Carry.Single().BandId);
    }

    [Fact]
    public async Task Backups_keep_cover_rules_and_step_photos()
    {
        var campaign = await CampaignAsync();
        var cover = await _photos.SaveAsync(Jpeg, "image/jpeg");
        var rulesPhoto = await _photos.SaveAsync(Jpeg, "image/jpeg");
        campaign.Cover = PhotoRef.Stored(cover);
        campaign.Rules = [CampaignBlock.OfText("Reglas"), CampaignBlock.OfPhoto(PhotoRef.Stored(rulesPhoto))];
        await _campaigns.SaveAsync(campaign);
        var backups = new BackupService(_bands, _photos, _saved, new InMemoryUserProfileStore(), Rules, _store);

        var created = await backups.CreateAsync();
        var read = await backups.ReadAsync(new MemoryStream(created.Content));

        Assert.Equal(2, read.Photos.Count(p => p.Key == cover || p.Key == rulesPhoto));
    }

    [Fact]
    public void Lost_gear_and_ammo_leave_the_match_sheet_and_stats_stay_in_range()
    {
        var mini = new Miniature { Name = "Pepa", Ammo = 3, Gear = [new Equipment { Name = "Pistola" }, new Equipment { Name = "Machete" }] };
        var carry = new MemberCarry { LostGear = ["pistola"], LostAmmo = true };

        var played = CarryEffects.Apply(mini, carry)!;

        Assert.Equal(["Machete"], played.Gear.Select(g => g.Name));
        Assert.Equal(0, played.Ammo);
        Assert.Equal(2, mini.Gear.Count);
        Assert.Same(mini, CarryEffects.Apply(mini, new MemberCarry()));
        Assert.Equal(1, CarryEffects.Stat("a", 1, -1));
        Assert.Equal(0, CarryEffects.Stat("ag", 1, -3));
        Assert.Equal(5, CarryEffects.Stat("f", 4, 1));
    }

    [Fact]
    public async Task Carry_of_a_mini_that_left_its_band_is_dropped()
    {
        var campaign = await CampaignAsync();
        var band = (await _bands.GetAsync(campaign.BandId))!;
        var gone = Guid.NewGuid();
        var lostBand = Guid.NewGuid();
        await _campaigns.SaveCarryAsync(campaign.Id, band.Id, band.Members[0].Id, "Morro", band.Name, new MemberCarry { Movement = 1 });
        await _campaigns.SaveCarryAsync(campaign.Id, band.Id, gone, "Fantasma", band.Name, new MemberCarry { Movement = 1 });
        await _campaigns.SaveCarryAsync(campaign.Id, lostBand, gone, "De fuera", "Borrada", new MemberCarry { Movement = 1 });

        var pruned = (await _campaigns.PruneCarryAsync(campaign.Id))!;

        Assert.Equal(["Morro", "De fuera"], pruned.Carry.Select(c => c.MemberName));
    }

    public ValueTask DisposeAsync() => _matches.DisposeAsync();
}
