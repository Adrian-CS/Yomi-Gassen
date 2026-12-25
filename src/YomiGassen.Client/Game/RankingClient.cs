using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using YomiGassen.Contracts;

namespace YomiGassen.Client.Game;

/// <summary>API REST de clasificaciones, perfil e historial.</summary>
public sealed class RankingClient(HttpClient http, GameClient game)
{
    private static readonly LeaderboardPage Empty = new([], null);

    public Task<SeasonView[]> SeasonsAsync() => GetAsync<SeasonView[]>(ApiRoutes.Seasons);

    public Task<LeaderboardPage> SeasonAsync(int? season, int after) =>
        GetAsync<LeaderboardPage>($"{ApiRoutes.SeasonLeaderboard}?after={after}{(season is null ? "" : $"&season={season}")}");

    public Task<LeaderboardPage> WeekAsync() => GetAsync<LeaderboardPage>(ApiRoutes.WeekLeaderboard);

    /// <summary>Vacía para quien aún no ha jugado o tiene una identidad caducada.</summary>
    public async Task<LeaderboardPage> FriendsAsync()
    {
        await game.LoadIdentityAsync();
        if (game.Token is null)
        {
            return Empty;
        }

        using var request = new HttpRequestMessage(HttpMethod.Get, ApiRoutes.FriendsLeaderboard);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", game.Token);
        using var response = await http.SendAsync(request);
        if (response.StatusCode == HttpStatusCode.Unauthorized)
        {
            return Empty;
        }

        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<LeaderboardPage>())!;
    }

    /// <returns><c>null</c> si no tiene partidas guardadas.</returns>
    public async Task<PlayerProfile?> ProfileAsync(Guid player)
    {
        using var response = await http.GetAsync($"{ApiRoutes.Players}/{player}");
        if (response.StatusCode == HttpStatusCode.NotFound)
        {
            return null;
        }

        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<PlayerProfile>();
    }

    public Task<RatingPoint[]> RatingAsync(Guid player) => GetAsync<RatingPoint[]>($"{ApiRoutes.Players}/{player}/rating");

    public Task<MissedWord[]> MissedAsync(Guid player) => GetAsync<MissedWord[]>($"{ApiRoutes.Players}/{player}/missed");

    public Task<MatchSummary[]> MatchesAsync(Guid player, Guid? before = null) =>
        GetAsync<MatchSummary[]>($"{ApiRoutes.Players}/{player}/matches{(before is null ? "" : $"?before={before}")}");

    private async Task<T> GetAsync<T>(string url) => (await http.GetFromJsonAsync<T>(url))!;
}
