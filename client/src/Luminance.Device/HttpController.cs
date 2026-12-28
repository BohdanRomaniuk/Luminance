using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using Luminance.Core.Films;
using Luminance.Core.Mapping;

namespace Luminance.Device;

/// <summary>A real controller, reached over the network.</summary>
public sealed class HttpController : IController
{
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(6), PatienceForFiles = TimeSpan.FromSeconds(20);
    private const int Attempts = 2;

    private readonly HttpClient _http;
    private readonly SemaphoreSlim _turn = new(1, 1);    // the controller deals with one request at a time
    private volatile bool _closed;

    /// <param name="address">A number or name, with the port if it is not 80.</param>
    public HttpController(string address)
    {
        Address = address;
        _http = new HttpClient(new SocketsHttpHandler
        {
            UseProxy = false,
            AllowAutoRedirect = false,
            ConnectTimeout = TimeSpan.FromSeconds(4),
            PooledConnectionLifetime = TimeSpan.Zero,    // it closes the connection after every answer
        })
        {
            BaseAddress = new Uri($"http://{address}/"),
            Timeout = Timeout.InfiniteTimeSpan,
        };
    }

    public string Address { get; }

    /// <summary>
    /// Makes an address out of what somebody typed in: "http://192.168.1.50/" and "192.168.1.50" mean the
    /// same. Null if it cannot be one.
    /// </summary>
    public static string? AddressFrom(string? typed)
    {
        string text = (typed ?? "").Trim();
        if (text.StartsWith("http://", StringComparison.OrdinalIgnoreCase)) text = text[7..];
        text = text.TrimEnd('/');
        if (text.Length == 0 || text.Any(c => char.IsWhiteSpace(c) || c is '/' or '@' or '?' or '#')) return null;
        return Uri.TryCreate($"http://{text}/", UriKind.Absolute, out Uri? uri) && uri.Host.Length > 0 ? uri.Authority : null;
    }

    public Task<ControllerStatus> GetStatusAsync(CancellationToken cancel = default) => ReadAsync("api/status", Answers.Default.ControllerStatus, cancel);

    public Task<ControllerSettings> GetSettingsAsync(CancellationToken cancel = default) =>
        ReadAsync("api/settings", Answers.Default.ControllerSettings, cancel);

    public Task<ControllerSettings> ChangeSettingsAsync(IReadOnlyDictionary<string, string> changes, CancellationToken cancel = default) =>
        ChangeAsync("api/settings", changes, Answers.Default.ControllerSettings, cancel);

    public Task<EffectCatalogue> GetEffectsAsync(CancellationToken cancel = default) => ReadAsync("api/effects", Answers.Default.EffectCatalogue, cancel);

    public async Task<int> ShowEffectAsync(EffectChoice choice, CancellationToken cancel = default)
    {
        var form = new Dictionary<string, string>();
        if (choice.Key is not null) form["effect"] = choice.Key;
        if (choice.Reset) form["reset"] = "1";
        if (choice.Text is not null) form["text"] = choice.Text;
        foreach ((string key, int value) in choice.Values ?? new Dictionary<string, int>()) form[key] = Number(value);
        return (await ChangeAsync("api/effect", form, Answers.Default.Changed, cancel).ConfigureAwait(false)).Rev;
    }

    public Task ShowTestAsync(TestPicture picture, int led = 0, int seconds = 10, CancellationToken cancel = default) => ChangeAsync("api/show",
        new Dictionary<string, string> { ["what"] = Name(picture), ["led"] = Number(led), ["seconds"] = Number(seconds) }, cancel);

    public Task<LedMap?> GetMapAsync(CancellationToken cancel = default) => ReadFileAsync("api/layout", file => LedMap.FromFile(file), cancel);

    public Task SendMapAsync(LedMap map, CancellationToken cancel = default) => SendFileAsync("api/layout", map.ToFile(), "tree.lmap", cancel);

    public Task<FilmList> GetFilmsAsync(CancellationToken cancel = default) => ReadAsync("api/films", Answers.Default.FilmList, cancel);

    public Task<Film?> GetFilmAsync(int slot, CancellationToken cancel = default) => ReadFileAsync($"api/film?slot={Number(slot)}", file => Film.FromFile(file), cancel);

    public Task SendFilmAsync(int slot, Film film, CancellationToken cancel = default) =>
        SendFileAsync($"api/film?slot={Number(slot)}", film.ToFile(), "picture.film", cancel);

    public Task DeleteFilmAsync(int slot, CancellationToken cancel = default) =>
        SendAsync(() => Change($"api/film?slot={Number(slot)}", null, HttpMethod.Delete), ConfirmAsync, cancel);

    public Task ShowDrawingAsync(Film film, int seconds = 60, CancellationToken cancel = default) =>
        SendFileAsync($"api/drawing?seconds={Number(seconds)}", film.ToFile(), "picture.film", cancel);

    public Task<byte[]> GetLiveAsync(CancellationToken cancel = default) => SendAsync(() => new HttpRequestMessage(HttpMethod.Get, "api/live"), async (answer, c) =>
    {
        await ThrowIfRefusedAsync(answer, c).ConfigureAwait(false);
        return await answer.Content.ReadAsByteArrayAsync(c).ConfigureAwait(false);
    }, cancel);

    public Task<NetworkList> GetNetworksAsync(bool search = false, CancellationToken cancel = default) =>
        ReadAsync(search ? "api/networks?search=1" : "api/networks", Answers.Default.NetworkList, cancel);

    public Task<WifiState> GetWifiAsync(CancellationToken cancel = default) => ReadAsync("api/wifi", Answers.Default.WifiState, cancel);

    public Task JoinWifiAsync(string name, string password, CancellationToken cancel = default) =>
        ChangeAsync("api/wifi", new Dictionary<string, string> { ["name"] = name, ["password"] = password }, cancel);

    public Task SetClockAsync(DateTimeOffset now, CancellationToken cancel = default) => ChangeAsync("api/time",
        new Dictionary<string, string> { ["utc"] = now.ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture) }, cancel);

    public Task ResetAsync(ResetTarget what, CancellationToken cancel = default) =>
        ChangeAsync("api/reset", new Dictionary<string, string> { ["what"] = Name(what) }, cancel);

    public Task RestartAsync(CancellationToken cancel = default) => ChangeAsync("api/restart", new Dictionary<string, string>(), cancel);

    public async Task<IScanLink> StartScanAsync(CancellationToken cancel = default)
    {
        ScanOffer offer = await ChangeAsync("api/scan", new Dictionary<string, string> { ["on"] = "1" }, Answers.Default.ScanOffer, cancel).ConfigureAwait(false);
        return await SocketScanLink.OpenAsync(Address, offer, cancel).ConfigureAwait(false);
    }

    /// <summary>Requests that are still on their way, and all later ones, end with <see cref="ControllerProblem.NoAnswer"/>.</summary>
    public void Dispose()
    {
        _closed = true;
        _http.Dispose();
    }

    private static string Number(int value) => value.ToString(CultureInfo.InvariantCulture);
    private static string Name<T>(T value) where T : struct, Enum => value.ToString().ToLowerInvariant();

    private static HttpRequestMessage Change(string path, HttpContent? content, HttpMethod? method = null)
    {
        var request = new HttpRequestMessage(method ?? HttpMethod.Post, path) { Content = content };
        // Without this header the controller changes nothing: a page on the internet cannot send it.
        request.Headers.Add("X-Requested-With", "luminance");
        return request;
    }

    private Task<T> ReadAsync<T>(string path, JsonTypeInfo<T> type, CancellationToken cancel) =>
        SendAsync(() => new HttpRequestMessage(HttpMethod.Get, path), (answer, c) => ParseAsync(answer, type, c), cancel);

    private Task<T> ChangeAsync<T>(string path, IReadOnlyDictionary<string, string> form, JsonTypeInfo<T> type, CancellationToken cancel) =>
        SendAsync(() => Change(path, new FormUrlEncodedContent(form)), (answer, c) => ParseAsync(answer, type, c), cancel);

    private Task ChangeAsync(string path, IReadOnlyDictionary<string, string> form, CancellationToken cancel) =>
        SendAsync(() => Change(path, new FormUrlEncodedContent(form)), ConfirmAsync, cancel);

    /// <returns>Null if the controller has no such file.</returns>
    private async Task<T?> ReadFileAsync<T>(string path, Func<byte[], T> parse, CancellationToken cancel) where T : class
    {
        byte[]? file = await SendAsync(() => new HttpRequestMessage(HttpMethod.Get, path), async (answer, c) =>
        {
            if (answer.StatusCode == HttpStatusCode.NotFound) return null;
            await ThrowIfRefusedAsync(answer, c).ConfigureAwait(false);
            return await answer.Content.ReadAsByteArrayAsync(c).ConfigureAwait(false);
        }, cancel, PatienceForFiles).ConfigureAwait(false);
        try
        {
            return file is null ? null : parse(file);
        }
        catch (InvalidDataException e)
        {
            throw new ControllerException(ControllerProblem.NotUnderstood, e.Message, e);
        }
    }

    private Task SendFileAsync(string path, byte[] file, string name, CancellationToken cancel) => SendAsync(() =>
    {
        var part = new ByteArrayContent(file);
        part.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
        return Change(path, new MultipartFormDataContent { { part, "file", name } });
    }, ConfirmAsync, cancel, PatienceForFiles);

    private static async Task<bool> ConfirmAsync(HttpResponseMessage answer, CancellationToken cancel)
    {
        await ThrowIfRefusedAsync(answer, cancel).ConfigureAwait(false);
        return true;
    }

    private static async Task<T> ParseAsync<T>(HttpResponseMessage answer, JsonTypeInfo<T> type, CancellationToken cancel)
    {
        await ThrowIfRefusedAsync(answer, cancel).ConfigureAwait(false);
        await using Stream json = await answer.Content.ReadAsStreamAsync(cancel).ConfigureAwait(false);
        return await JsonSerializer.DeserializeAsync(json, type, cancel).ConfigureAwait(false) ?? throw new JsonException("Empty answer.");
    }

    private static async Task ThrowIfRefusedAsync(HttpResponseMessage answer, CancellationToken cancel)
    {
        if (answer.IsSuccessStatusCode) return;
        // The reasons of the controller are one sentence; a page of a router is none.
        string reason = await answer.Content.ReadAsStringAsync(cancel).ConfigureAwait(false);
        bool own = answer.Content.Headers.ContentType?.MediaType == "text/plain" && reason.Length is > 0 and < 300;
        throw own
            ? new ControllerException(ControllerProblem.Refused, reason)
            : new ControllerException(ControllerProblem.NotUnderstood, $"Answer {(int)answer.StatusCode}.");
    }

    /// <summary>
    /// Sends a request, a second time if there is no answer: the Wi-Fi of the controller sometimes loses one.
    /// All requests may arrive twice without harm.
    /// </summary>
    private async Task<T> SendAsync<T>(Func<HttpRequestMessage> make, Func<HttpResponseMessage, CancellationToken, Task<T>> read, CancellationToken cancel,
        TimeSpan? patience = null)
    {
        await _turn.WaitAsync(cancel).ConfigureAwait(false);
        try
        {
            for (int attempt = 1; ; ++attempt)
            {
                using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancel);
                limit.CancelAfter(patience ?? Patience);
                try
                {
                    using HttpRequestMessage request = make();
                    using HttpResponseMessage answer = await _http.SendAsync(request, limit.Token).ConfigureAwait(false);
                    return await read(answer, limit.Token).ConfigureAwait(false);
                }
                catch (JsonException e)
                {
                    throw new ControllerException(ControllerProblem.NotUnderstood, "Not the answer of a Luminance controller.", e);
                }
                catch (Exception e) when (e is HttpRequestException or IOException or ObjectDisposedException or OperationCanceledException && !cancel.IsCancellationRequested)
                {
                    if (attempt >= Attempts || _closed) throw new ControllerException(ControllerProblem.NoAnswer, $"No answer from {Address}.", e);
                }
            }
        }
        finally
        {
            _turn.Release();
        }
    }
}
