using Punkartuchera.Core.Models;
using Punkartuchera.Relay.Contracts;

namespace Punkartuchera.Core.Matches;

/// <summary>
/// Reglas para poner de acuerdo los dos móviles de una partida en línea: qué ronda y qué misión valen
/// cuando llegan cambios cruzados, qué se sabe de los miembros del rival y qué mensajes se le mandan.
/// No guarda nada ni habla con el relé: solo cambia la partida que recibe.
/// </summary>
internal static class MatchSync
{
    internal static bool ApplyRound(ActiveMatch match, int? round, long? stamp, bool? over)
    {
        if (round is not { } r || stamp is not { } s)
        {
            return false;
        }

        var newer = s > match.RoundStamp || (s == match.RoundStamp && r > match.Round);
        if (!newer)
        {
            return false;
        }

        var changed = r != match.Round;
        match.Round = r;
        match.RoundStamp = s;
        match.Over = over == true;
        ClearReady(match);
        if (changed)
        {
            ResetActivations(match);
        }

        return changed;
    }

    /// <summary>Cambia de ronda desde este móvil: sube el reloj, nadie ha actuado y nadie está listo.</summary>
    internal static void ChangeRound(ActiveMatch match, int round)
    {
        match.Round = round;
        match.Over = false;
        match.RoundStamp = Math.Min(match.RoundStamp + 1, ActiveMatch.MaxRoundStamp);
        ResetActivations(match);
        ClearReady(match);
    }

    internal static void ClearReady(ActiveMatch match)
    {
        match.OwnReady = null;
        match.RivalReady = null;
    }

    /// <summary>
    /// Apunta la ronda a la que quiere pasar el rival. Si la pidió con otra ronda en pantalla, ya no vale.
    /// Devuelve true si los dos querían la misma y la ronda ha pasado.
    /// </summary>
    internal static bool ApplyRivalReady(ActiveMatch match, int? ready, long? stamp)
    {
        match.RivalReady = stamp == match.RoundStamp ? ready : null;
        if (match.RivalReady is not { } round || match.OwnReady != round)
        {
            return false;
        }

        ChangeRound(match, round);
        return true;
    }

    /// <summary>Gana el reloj más alto; si empatan, la del anfitrión, o con reloj 0 (al entrar) la que haya.</summary>
    internal static void ApplyMission(ActiveMatch match, string? mission, long? stamp)
    {
        if (stamp is not { } s || (mission is not null && Missions.MissionCatalog.Find(mission) is null))
        {
            return;
        }

        if (mission == match.MissionId)
        {
            match.MissionStamp = Math.Max(match.MissionStamp, s);
            return;
        }

        var newer = s > match.MissionStamp
            || (s == match.MissionStamp && (s == 0 ? mission is not null : match.Mode == MatchMode.Guest));
        if (newer)
        {
            match.MissionId = mission;
            match.MissionStamp = s;
        }
    }

    /// <summary>Como la misión: gana el reloj más alto; si empatan, el del anfitrión, o con reloj 0 el que haya.</summary>
    internal static void ApplyMap(ActiveMatch match, string? query, long? stamp)
    {
        if (stamp is not { } s)
        {
            return;
        }

        var map = MatchMap.FromQuery(query);
        if (query is not null && map is null)
        {
            return;
        }

        if (map?.Query == match.Map?.Query)
        {
            match.MapStamp = Math.Max(match.MapStamp, s);
            return;
        }

        var newer = s > match.MapStamp
            || (s == match.MapStamp && (s == 0 ? map is not null : match.Mode == MatchMode.Guest));
        if (newer)
        {
            match.Map = map;
            match.MapStamp = s;
        }
    }

    /// <summary>Pone el estado que manda el rival y devuelve los miembros suyos que acaban de salir de la infiltración.</summary>
    internal static List<int> ApplyRivalMembers(ActiveMatch match, List<MemberFlags>? flags)
    {
        var appeared = new List<int>();
        if (flags is null)
        {
            return appeared;
        }

        for (var i = 0; i < Math.Min(flags.Count, match.Rival.Count); i++)
        {
            if (match.Rival[i].Hidden && !flags[i].Hidden)
            {
                appeared.Add(i);
            }

            match.Rival[i].Activated = flags[i].Activated;
            match.Rival[i].Down = flags[i].Down;
            match.Rival[i].Hidden = flags[i].Hidden;
        }

        return appeared;
    }

    internal static void ApplyRivalCounters(ActiveMatch match, MatchMessage message)
    {
        if (message.Score is { } score)
        {
            match.RivalScore = score;
        }

        if (message.Counters is { } counters)
        {
            match.RivalCounters = new Dictionary<string, int>(counters, StringComparer.Ordinal);
        }
    }

    internal static void ResetActivations(ActiveMatch match)
    {
        foreach (var member in match.Own.Concat(match.Rival))
        {
            member.Activated = false;
        }
    }

    internal static MatchMessage HelloMessage(ActiveMatch match, bool reply) => new()
    {
        Type = MessageTypes.Hello,
        Band = match.OwnPayload,
        Reply = reply,
        Round = match.Round,
        Stamp = match.RoundStamp,
        Over = match.Over ? true : null,
        Members = Flags(match.Own),
        Score = match.OwnScore,
        Counters = match.OwnCounters,
        Pictures = match.OwnPictures is { Count: > 0 } pictures ? pictures : null,
        Mission = match.MissionId,
        MissionStamp = match.MissionStamp,
        Ready = match.OwnReady,
        Map = match.Map?.Query,
        MapStamp = match.MapStamp,
    };

    internal static MatchMessage MapMessage(ActiveMatch match) => new()
    {
        Type = MessageTypes.Map,
        Map = match.Map?.Query,
        MapStamp = match.MapStamp,
    };

    internal static MatchMessage MissionMessage(ActiveMatch match) => new()
    {
        Type = MessageTypes.Mission,
        Mission = match.MissionId,
        MissionStamp = match.MissionStamp,
    };

    internal static MatchMessage ReadyMessage(ActiveMatch match) => new()
    {
        Type = MessageTypes.Ready,
        Ready = match.OwnReady,
        Stamp = match.RoundStamp,
    };

    internal static MatchMessage StatusMessage(ActiveMatch match) => new()
    {
        Type = MessageTypes.Status,
        Members = Flags(match.Own),
        Score = match.OwnScore,
        Counters = match.OwnCounters,
    };

    internal static MatchMessage RoundMessage(ActiveMatch match) => new()
    {
        Type = MessageTypes.Round,
        Round = match.Round,
        Stamp = match.RoundStamp,
        Over = match.Over ? true : null,
    };

    internal static List<MemberFlags> Flags(List<MatchMember> members) =>
        members.Select(m => new MemberFlags { Activated = m.Activated, Down = m.Down, Hidden = m.Hidden }).ToList();

    internal static List<int> PicturesOf(Band band) =>
        band.Members
            .Select((m, i) => (m, i))
            .Where(x => x.m.Photo is { Source: PhotoSource.Stored or PhotoSource.Official })
            .Select(x => x.i)
            .ToList();

    internal static List<MatchMember> MembersFrom(Band band) =>
        band.Members.Select(m => new MatchMember { MemberId = m.Id, Name = m.Name, Role = m.Role }).ToList();
}
