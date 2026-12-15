using Punkartuchera.Core.Backup;
using Punkartuchera.Core.Matches;
using Punkartuchera.Core.Missions;
using Punkartuchera.Core.Models;
using Punkartuchera.Core.Rules;
using Punkartuchera.Core.Services;
using Punkartuchera.Core.Sharing;

namespace Punkartuchera.Core.Campaigns;

/// <summary>
/// Deja una campaña lista para guardarla, venga de la pantalla, de una copia o de un archivo de un colega:
/// sin nulos, textos y listas con tope, misiones y bichos que existen y fotos que la app sabe enseñar.
/// </summary>
public static class CampaignSanitizer
{
    public static void Tidy(Campaign campaign, IRulesCatalog rules)
    {
        campaign.Name = RivalBandSanitizer.CleanText(campaign.Name, Campaign.MaxNameLength);
        campaign.Description = NullIfEmpty(RivalBandSanitizer.CleanText(campaign.Description, Campaign.MaxDescriptionLength));
        campaign.BandName = RivalBandSanitizer.CleanText(campaign.BandName, BandService.MaxNameLength);
        campaign.Cover = Photo(campaign.Cover, rules);
        campaign.Rules = Blocks(campaign.Rules, rules);
        campaign.Carry = (campaign.Carry ?? [])
            .Where(c => c?.Carry is not null && c.BandId != Guid.Empty && c.MemberId != Guid.Empty)
            .GroupBy(c => (c.BandId, c.MemberId))
            .Select(g => g.Last())
            .Take(Campaign.MaxCarry)
            .ToList();
        foreach (var carry in campaign.Carry)
        {
            carry.MemberName = RivalBandSanitizer.CleanText(carry.MemberName, BandService.MaxNameLength);
            carry.BandName = RivalBandSanitizer.CleanText(carry.BandName, BandService.MaxNameLength);
            carry.Carry.Tidy();
        }

        campaign.Carry.RemoveAll(c => c.Carry.IsEmpty);
        if (campaign.Minicampaign is not null && !CampaignService.Minicampaigns.Contains(campaign.Minicampaign))
        {
            campaign.Minicampaign = null;
        }

        campaign.Profiles = (campaign.Profiles ?? []).OfType<CampaignProfile>().Take(Campaign.MaxProfiles).ToList();
        var profileIds = new HashSet<Guid>();
        foreach (var profile in campaign.Profiles)
        {
            if (!profileIds.Add(profile.Id))
            {
                profile.Id = Guid.NewGuid();
                profileIds.Add(profile.Id);
            }

            Tidy(profile, rules);
        }

        campaign.Profiles.RemoveAll(p => p.Name.Length == 0);
        profileIds = campaign.Profiles.Select(p => p.Id).ToHashSet();

        campaign.Steps = (campaign.Steps ?? []).OfType<CampaignStep>().Take(Campaign.MaxSteps).ToList();
        var stepIds = new HashSet<Guid>();
        foreach (var step in campaign.Steps)
        {
            if (!stepIds.Add(step.Id))
            {
                step.Id = Guid.NewGuid();
                stepIds.Add(step.Id);
            }

            step.MissionId = MissionCatalog.Find(step.MissionId)?.Id;
            step.Title = NullIfEmpty(RivalBandSanitizer.CleanText(step.Title, CampaignStep.MaxTitleLength));
            // Los pasos de antes tenían un texto y una foto: pasan a ser sus primeros bloques.
            step.EnsureBlocks();
            step.Blocks = step.MissionId is null ? Blocks(step.Blocks, rules) : [];
            step.HiddenProfiles = (step.HiddenProfiles ?? []).Where(profileIds.Contains).Distinct().ToList();
        }

        // Un paso escrito a mano sin título no se sabría qué es.
        campaign.Steps.RemoveAll(s => s.MissionId is null && s.Title is null);

        campaign.Matches = (campaign.Matches ?? []).OfType<ActiveMatch>().Take(Campaign.MaxMatches).ToList();
        foreach (var match in campaign.Matches)
        {
            BackupService.TidyMatch(match);
        }
    }

    private static void Tidy(CampaignProfile profile, IRulesCatalog rules)
    {
        profile.Count = Math.Clamp(profile.Count, 1, CampaignProfile.MaxCount);
        profile.Photo = Photo(profile.Photo, rules);
        profile.Weapon = NullIfEmpty(RivalBandSanitizer.CleanText(profile.Weapon, CampaignProfile.MaxTextLength));
        profile.Rules = NullIfEmpty(RivalBandSanitizer.CleanText(profile.Rules, CampaignProfile.MaxTextLength));
        var stats = profile.Stats ?? [];
        profile.Stats = rules.Stats
            .Where(s => stats.ContainsKey(s.Key))
            .ToDictionary(s => s.Key, s => Math.Clamp(stats[s.Key], s.Min, s.Max));

        switch (profile.Kind)
        {
            case CampaignProfileKind.Mission:
                var creature = CampaignService.FindMissionCreature(profile.MissionId, profile.CreatureId);
                profile.Name = creature?.Name ?? string.Empty;
                profile.Npc = null;
                profile.FactionId = null;
                break;

            case CampaignProfileKind.Npc when profile.Npc is not null:
                // La ficha pasa por el mismo filtro que la de una banda que llega de fuera.
                var wrapper = new Band { Name = "NPC", FactionId = profile.FactionId ?? string.Empty, Members = [profile.Npc] };
                RivalBandSanitizer.LimitContent(wrapper, rules);
                profile.Npc = wrapper.Members.FirstOrDefault();
                profile.FactionId = rules.FindFaction(wrapper.FactionId)?.Id;
                profile.Name = profile.Npc?.Name ?? string.Empty;
                profile.Photo = profile.Npc?.Photo;
                profile.MissionId = profile.CreatureId = null;
                break;

            case CampaignProfileKind.Npc:
                profile.Name = string.Empty;
                break;

            default:
                profile.Kind = CampaignProfileKind.Creature;
                profile.Name = RivalBandSanitizer.CleanText(profile.Name, BandService.MaxNameLength);
                profile.Npc = null;
                profile.FactionId = profile.MissionId = profile.CreatureId = null;
                break;
        }
    }

    /// <summary>Bloques con tope: sin vacíos, cada uno texto o foto, y como mucho las fotos que caben.</summary>
    private static List<CampaignBlock> Blocks(List<CampaignBlock>? blocks, IRulesCatalog rules)
    {
        var result = new List<CampaignBlock>();
        var photos = 0;
        foreach (var block in (blocks ?? []).OfType<CampaignBlock>())
        {
            if (Photo(block.Photo, rules) is { } photo)
            {
                if (photos++ < CampaignBlock.MaxPhotos)
                {
                    result.Add(CampaignBlock.OfPhoto(photo));
                }
            }
            else if (NullIfEmpty(RivalBandSanitizer.CleanText(block.Text, CampaignBlock.MaxTextLength)) is { } text)
            {
                result.Add(CampaignBlock.OfText(text));
            }
        }

        return result.Take(CampaignBlock.MaxBlocks).ToList();
    }

    private static PhotoRef? Photo(PhotoRef? photo, IRulesCatalog rules) => photo switch
    {
        { Source: PhotoSource.Stored } stored when !string.IsNullOrEmpty(stored.Key) => stored,
        { Source: PhotoSource.Stock } stock when StockPortraits.Exists(stock.Key) => stock,
        { Source: PhotoSource.Official } official when rules.IsOfficialPhoto(official.Key) => official,
        _ => null,
    };

    private static string? NullIfEmpty(string text) => text.Length == 0 ? null : text;
}
