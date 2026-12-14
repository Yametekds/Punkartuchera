using System.Text;
using Punkartuchera.Core.Campaigns;
using Punkartuchera.Core.Matches;
using Punkartuchera.Core.Models;
using Punkartuchera.Core.Rules;
using Punkartuchera.Core.Storage;

namespace Punkartuchera.Core.Tests;

public class CampaignExchangeTests
{
    private static readonly RulebookCatalog Rules = new(RulebookLoader.LoadEmbedded());
    private static readonly byte[] Jpeg = [0xFF, 0xD8, 0xFF, 0xE0, 1, 2, 3];
    private static readonly byte[] TablePhoto = [0xFF, 0xD8, 0xFF, 0xE0, 9, 9, 9];

    private readonly Device _mine = new();
    private readonly Device _mate = new();

    private sealed class Device
    {
        public InMemoryBandRepository Bands { get; } = new();
        public InMemoryPhotoStore Photos { get; } = new();
        public InMemoryCampaignStore Store { get; } = new();

        public CampaignExchangeService Exchange => new(Store, Bands, Photos, Rules);

        public async Task<Band> AddBandAsync(string name)
        {
            var band = new Band { Name = name, FactionId = "chatarreros" };
            await Bands.SaveAsync(band);
            return band;
        }
    }

    private async Task<Campaign> MyCampaignAsync()
    {
        var cover = await _mine.Photos.SaveAsync(Jpeg, "image/jpeg");
        var table = await _mine.Photos.SaveAsync(TablePhoto, "image/jpeg");
        var npc = new Miniature { Name = "Marinero", Role = "Marinero", Ammo = 2, Gear = [new Equipment { Name = "Arpón" }] };
        var campaign = new Campaign
        {
            Name = "Verano chungo",
            Description = "Tres misiones y una piscina",
            BandName = "Los Oxidados",
            BandId = Guid.NewGuid(),
            Cover = PhotoRef.Stored(cover),
            Steps = [new CampaignStep { Title = "La alcantarilla", Text = "Bajad" }],
            Profiles =
            [
                new CampaignProfile { Kind = CampaignProfileKind.Creature, Name = "Rata gigante", Stats = new() { ["d"] = 4 } },
                new CampaignProfile { Kind = CampaignProfileKind.Npc, FactionId = "craabianos", Npc = npc },
            ],
            Matches = [new ActiveMatch { OwnBandName = "Los Oxidados", OwnScore = 3, Photos = [new MatchPhoto { Key = table, Round = 1 }] }],
        };
        await _mine.Store.SaveAsync(campaign);
        return campaign;
    }

    private async Task<CampaignFile> ShareAsync(Campaign campaign, bool withProgress)
    {
        var exported = await _mine.Exchange.ExportAsync(campaign.Id, withProgress);
        Assert.EndsWith(CampaignExchangeService.FileExtension, exported.FileName, StringComparison.Ordinal);
        return await _mate.Exchange.ReadAsync(new MemoryStream(exported.Content));
    }

    [Fact]
    public async Task Without_progress_a_mate_gets_the_campaign_but_not_my_band_or_matches()
    {
        var campaign = await MyCampaignAsync();
        var file = await ShareAsync(campaign, withProgress: false);
        var band = await _mate.AddBandAsync("Las Ratas");

        var imported = await _mate.Exchange.ImportAsync(file, band.Id);

        Assert.Equal(("Verano chungo", "Las Ratas", band.Id), (imported.Name, imported.BandName, imported.BandId));
        Assert.Empty(imported.Matches);
        Assert.Equal(["Rata gigante", "Marinero"], imported.Profiles.Select(p => p.Name));
        Assert.Equal(2, imported.Profiles[1].Npc!.Ammo);
        Assert.Equal("La alcantarilla", imported.Steps.Single().Title);
        Assert.Equal(Jpeg, (await _mate.Photos.GetAsync(imported.Cover!.Key))!.Data);
    }

    [Fact]
    public async Task With_progress_the_matches_and_their_photos_travel_too()
    {
        var campaign = await MyCampaignAsync();
        var file = await ShareAsync(campaign, withProgress: true);
        var band = await _mate.AddBandAsync("Los Oxidados");

        var imported = await _mate.Exchange.ImportAsync(file, band.Id);

        var match = imported.Matches.Single();
        Assert.Equal(3, match.OwnScore);
        Assert.Equal(TablePhoto, (await _mate.Photos.GetAsync(match.Photos.Single().Key))!.Data);
    }

    [Fact]
    public async Task Importing_again_updates_the_campaign_and_keeps_my_matches()
    {
        var campaign = await MyCampaignAsync();
        var band = await _mate.AddBandAsync("Las Ratas");
        var first = await _mate.Exchange.ImportAsync(await ShareAsync(campaign, false), band.Id);
        first.Matches.Add(new ActiveMatch { OwnBandName = "Las Ratas", RivalScore = 5 });
        await _mate.Store.SaveAsync(first);

        campaign.Name = "Verano chungo 2";
        await _mine.Store.SaveAsync(campaign);
        var again = await _mate.Exchange.ImportAsync(await ShareAsync(campaign, false), band.Id);

        Assert.Equal(first.Id, again.Id);
        Assert.Equal("Verano chungo 2", again.Name);
        Assert.Equal(5, (await _mate.Store.GetAsync(first.Id))!.Matches.Single().RivalScore);
        Assert.Single(await _mate.Store.GetAllAsync());
    }

    [Theory]
    [InlineData("no es json")]
    [InlineData("{\"format\":\"punkartuchera-backup\",\"campaign\":{}}")]
    [InlineData("{\"format\":\"punkartuchera-campaign\",\"version\":99,\"campaign\":{\"name\":\"x\"}}")]
    public async Task Broken_files_are_refused(string content)
    {
        await Assert.ThrowsAsync<CampaignException>(() => _mate.Exchange.ReadAsync(new MemoryStream(Encoding.UTF8.GetBytes(content))));
    }

    [Fact]
    public async Task Files_from_outside_are_cleaned()
    {
        var json = """
            {"format":"punkartuchera-campaign","version":1,"campaign":{"name":"Trampa","steps":[{"missionId":"inventada"},{"title":"Vale"}],
             "profiles":[{"kind":"Creature","name":"Bicho","count":500,"photo":{"source":"Official","key":"https://malo.example/x.jpg"}}]}}
            """;

        var file = await _mate.Exchange.ReadAsync(new MemoryStream(Encoding.UTF8.GetBytes(json)));

        Assert.Equal(["Vale"], file.Campaign.Steps.Select(s => s.Title));
        Assert.Equal(CampaignProfile.MaxCount, file.Campaign.Profiles.Single().Count);
        Assert.Null(file.Campaign.Profiles.Single().Photo);
    }
}
