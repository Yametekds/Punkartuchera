using Punkartuchera.Core.Players;

namespace Punkartuchera.Core.Tests;

public class PlayerFinderTests
{
    private static readonly PlayerPlace Alcala = new("Alcalá de Henares", "España", 40.482, -3.364);

    [Fact]
    public void Distance_between_Madrid_and_Barcelona_is_about_500_km()
    {
        var km = Geo.DistanceKm(40.417, -3.704, 41.388, 2.170);
        Assert.InRange(km, 495, 510);
    }

    [Theory]
    [InlineData(40.48731, -3.36412, 40.5, -3.35)]
    [InlineData(-34.60372, -58.38159, -34.6, -58.4)]
    public void Blur_snaps_coordinates_to_a_5_km_grid(double lat, double lon, double expectedLat, double expectedLon)
    {
        var (blurredLat, blurredLon) = Geo.Blur(lat, lon);
        Assert.Equal(expectedLat, blurredLat, 6);
        Assert.Equal(expectedLon, blurredLon, 6);
    }

    [Theory]
    [InlineData(0.4, 0)]
    [InlineData(4.9, 0)]
    [InlineData(12.6, 15)]
    [InlineData(27.4, 25)]
    public void Distances_are_shown_in_steps_of_5_km(double km, int shown) =>
        Assert.Equal(shown, Geo.RoundForDisplay(km));

    [Theory]
    [InlineData(50, 25, 20, true)]
    [InlineData(50, 25, 30, false)]
    [InlineData(10, 200, 30, false)]
    public void Players_only_see_each_other_inside_both_radii(int mine, int theirs, double km, bool expected)
    {
        var now = DateTimeOffset.UnixEpoch;
        Assert.Equal(expected, PlayerFinderRules.SeeEachOther(new(Alcala, mine, true, now), new(Alcala, theirs, true, now), km));
    }

    [Theory]
    [InlineData("  hola   rival  ", "hola rival")]
    [InlineData("   ", null)]
    [InlineData(null, null)]
    public void Messages_are_trimmed_and_empty_ones_rejected(string? text, string? expected) =>
        Assert.Equal(expected, PlayerFinderRules.CleanMessage(text));

    [Fact]
    public void Long_messages_are_cut_to_the_limit() =>
        Assert.Equal(PlayerFinderRules.MaxMessageLength, PlayerFinderRules.CleanMessage(new string('a', 1500))!.Length);

    [Fact]
    public async Task Nothing_works_without_signing_in()
    {
        var api = new SimulatedPlayerFinderApi();
        await Assert.ThrowsAsync<PlayerFinderException>(() => api.GetProfileAsync());
        await Assert.ThrowsAsync<PlayerFinderException>(() => api.FindPlayersAsync());
    }

    [Fact]
    public async Task Search_needs_a_saved_profile()
    {
        var api = await SignedInAsync();
        await Assert.ThrowsAsync<PlayerFinderException>(() => api.FindPlayersAsync());
    }

    [Fact]
    public async Task Finds_active_players_inside_both_radii_nearest_first()
    {
        var api = await SignedInAsync();
        await api.SaveProfileAsync(Alcala, 50, true);

        var found = await api.FindPlayersAsync();

        // Dinamo solo se mueve 10 km pero está en la misma ciudad; Getafe está descansando
        // y Toledo y Segovia quedan a más de 50 km.
        Assert.Equal(["Dinamo", "La Reina del Óxido", "Sajarratas", "Chatarrero Loco"], found.Select(p => p.Alias));
        Assert.DoesNotContain(found, p => p.Alias == "Bonzo Quemado");
        Assert.All(found, p => Assert.Equal(0, p.DistanceKm % 5));
    }

    [Fact]
    public async Task Rejects_radius_outside_the_options()
    {
        var api = await SignedInAsync();
        await Assert.ThrowsAsync<PlayerFinderException>(() => api.SaveProfileAsync(Alcala, 33, true));
    }

    [Fact]
    public async Task Deleting_the_profile_forgets_it()
    {
        var api = await SignedInAsync();
        await api.SaveProfileAsync(Alcala, 50, false);
        await api.DeleteProfileAsync();
        Assert.Null(await api.GetProfileAsync());
    }

    [Fact]
    public async Task Place_comes_from_the_nearest_city_and_search_ignores_accents()
    {
        var api = await SignedInAsync();
        var (lat, lon) = Geo.Blur(40.4873, -3.3641);

        Assert.Equal("Alcalá de Henares", (await api.FindPlaceAsync(lat, lon))?.City);
        Assert.Null(await api.FindPlaceAsync(0, -30));
        Assert.Contains(await api.SearchPlacesAsync("alcala"), p => p.City == "Alcalá de Henares");
        Assert.Equal(2, (await api.SearchPlacesAsync("guadalajara")).Count);
        Assert.Empty(await api.SearchPlacesAsync("a"));
    }

    [Fact]
    public async Task Chat_gets_a_reply_with_unread_count()
    {
        var api = await SignedInAsync(TimeSpan.Zero);
        var received = new TaskCompletionSource<ChatMessage>();
        api.MessageReceived += m => received.TrySetResult(m);

        var chat = await api.OpenChatAsync("p1");
        await api.SendMessageAsync(chat.Id, "¿Partida el sábado?");
        var reply = await received.Task.WaitAsync(TimeSpan.FromSeconds(5));

        Assert.False(reply.Mine);
        Assert.Equal(1, (await api.GetChatsAsync()).Single().Unread);
        var messages = await api.GetMessagesAsync(chat.Id);
        Assert.Equal([true, false], messages.Select(m => m.Mine));
        Assert.Equal(0, (await api.GetChatsAsync()).Single().Unread);
    }

    [Fact]
    public async Task Opening_the_same_player_twice_reuses_the_chat()
    {
        var api = await SignedInAsync();
        var first = await api.OpenChatAsync("p2");
        var second = await api.OpenChatAsync("p2");
        Assert.Equal(first.Id, second.Id);
    }

    [Fact]
    public async Task Blocked_players_disappear_from_search_and_chats()
    {
        var api = await SignedInAsync();
        await api.SaveProfileAsync(Alcala, 50, true);
        await api.OpenChatAsync("p1");

        await api.BlockAsync("p1");

        Assert.DoesNotContain(await api.FindPlayersAsync(), p => p.Id == "p1");
        Assert.Empty(await api.GetChatsAsync());
        await Assert.ThrowsAsync<PlayerFinderException>(() => api.OpenChatAsync("p1"));
    }

    [Fact]
    public async Task Reports_and_deleted_chats_are_recorded()
    {
        var api = await SignedInAsync();
        var chat = await api.OpenChatAsync("p3");

        await api.ReportAsync("p3", "Insultos");
        await api.DeleteChatAsync(chat.Id);

        Assert.Equal(("p3", "Insultos"), api.Reports.Single());
        Assert.Empty(await api.GetChatsAsync());
    }

    [Fact]
    public async Task Signing_out_forgets_everything()
    {
        var api = await SignedInAsync();
        await api.SaveProfileAsync(Alcala, 50, true);
        await api.SignOutAsync();
        await api.SignInAsync();

        Assert.Null(await api.GetProfileAsync());
    }

    private static async Task<SimulatedPlayerFinderApi> SignedInAsync(TimeSpan? replyDelay = null)
    {
        var api = new SimulatedPlayerFinderApi(replyDelay: replyDelay ?? TimeSpan.FromHours(1));
        await api.SignInAsync();
        return api;
    }
}
