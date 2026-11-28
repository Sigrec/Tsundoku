using System.Text.RegularExpressions;
using System.Web;
using Tsundoku.Helpers;
using static Tsundoku.Models.Enums.SeriesGenreModel;

namespace Tsundoku.Clients;

/// <summary>
/// Client for querying the MangaDex API for manga metadata, covers, and staff information.
/// </summary>
public sealed partial class MangaDex(IHttpClientFactory httpClientFactory)
{
    private static readonly Logger _logger = LogManager.GetCurrentClassLogger();
    private readonly HttpClient _mangadexClient = httpClientFactory.CreateClient("MangaDexClient");

    /// <summary>Maximum number of concurrent requests when fetching staff relationships.</summary>
    private const int MaxConcurrentRequests = 5;

    /// <summary>Separator used between staff names in the formatted output.</summary>
    private const string StaffSeparator = " | ";

    /// <summary>Length of the staff separator, used when trimming trailing separators.</summary>
    private static readonly int _staffSeparatorLength = StaffSeparator.Length;

    /// <summary>Preferred language code for biography lookups.</summary>
    private const string PreferredBiographyLanguage = "en";

    [GeneratedRegex(@"(?:(?:\n\n---\n\*\*Links:\*\*)|\n{3,}---|\n\n\*\*|\[(?:Official|Wikipedia).*?\]|\n___\n|\r\n\s+\r\n|\*\*\*Won.*)[\s\S]*|- Winner.*$", RegexOptions.Multiline | RegexOptions.IgnoreCase)]
    private static partial Regex MangaDexDescCleanupRegex();

    [GeneratedRegex(@"(?<=\bNative\b[^:\n]*:\s*)(?:[\p{P}\s_]+)?(.+?)(?=[\p{P}\p{S}\s]|$)", RegexOptions.IgnoreCase | RegexOptions.Multiline)]
    private static partial Regex NativeStaffRegex();

    [GeneratedRegex(@"\(([^()\n]+)\)")]
    private static partial Regex NativeStaffFallbackRegex();

    [GeneratedRegex(@"\s*\([^)]*\)")]
    private static partial Regex StaffNameRegex();

    [GeneratedRegex(@"[ \t]*\r?\n(?:[ \t]*\r?\n){2,}")]
    private static partial Regex ExcessNewlinesRegex();

    /// <summary>
    /// Asynchronously retrieves MangaDex series data by its title.
    /// Logs and handles HTTP and JSON errors, and URL-encodes the title.
    /// </summary>
    /// <param name="title">The series title to search for on MangaDex.</param>
    /// <returns>
    /// A <see cref="JsonDocument"/> containing the series data, or <c>null</c> if the request fails.
    /// </returns>
    public async Task<JsonDocument?> GetSeriesByTitleAsync(string title)
    {
        try
        {
            string encodedTitle = HttpUtility.UrlEncode(title);

            Dictionary<string, string> query = new()
            {
                ["title"] = encodedTitle,
                ["order[relevance]"] = "desc"
            };

            string queryString = string.Join('&', query.Select(kvp => $"{kvp.Key}={kvp.Value}"));
            string endpoint = $"manga?{queryString}";

            _logger.Debug("MangaDex: Getting series by title async \"{BaseAddress}{Endpoint}\"", _mangadexClient.BaseAddress, endpoint);

            using HttpResponseMessage response = await _mangadexClient.GetAsync(endpoint);
            response.EnsureSuccessStatusCode();

            using Stream stream = await response.Content.ReadAsStreamAsync();
            return await JsonDocument.ParseAsync(stream);
        }
        catch (HttpRequestException ex)
        {
            _logger.Error(ex, "HTTP error while getting series for title: {Title}", title);
        }
        catch (JsonException ex)
        {
            _logger.Error(ex, "JSON parsing error for series title: {Title}", title);
        }
        catch (Exception ex)
        {
            _logger.Error(ex, "Unexpected error for series title: {Title}", title);
        }

        return null;
    }

    /// <summary>
    /// Asynchronously retrieves MangaDex series data by its unique series ID.
    /// </summary>
    /// <param name="id">The unique MangaDex series ID.</param>
    /// <returns>
    /// A <see cref="JsonDocument"/> containing the series data, or <c>null</c> if the request fails.
    /// </returns>
    public async Task<JsonDocument?> GetSeriesByIdAsync(string id)
    {
        try
        {
            string endpoint = $"manga/{id}";
            _logger.Debug("Getting series by ID async {Uri}", _mangadexClient.BaseAddress + endpoint);

            using HttpResponseMessage response = await _mangadexClient.GetAsync(endpoint);
            response.EnsureSuccessStatusCode();

            using Stream stream = await response.Content.ReadAsStreamAsync();
            return await JsonDocument.ParseAsync(stream);
        }
        catch (HttpRequestException ex)
        {
            _logger.Error(ex, "MangaDex HTTP error while getting series for ID: {Id}", id);
        }
        catch (JsonException ex)
        {
            _logger.Error(ex, "MangaDex JSON parsing error for series ID: {Id}", id);
        }
        catch (Exception ex)
        {
            _logger.Error(ex, "MangaDex unexpected error for series ID: {Id}", id);
        }

        return null;
    }

    /// <summary>
    /// Asynchronously retrieves the author name for a given MangaDex author ID.
    /// </summary>
    /// <param name="id">The unique MangaDex author ID.</param>
    /// <param name="type">The relationship type (e.g., "author"), used for logging.</param>
    /// <returns>
    /// The author's name if found, or <c>null</c> if the request fails.
    /// </returns>
    public async Task<(string name, string? bio)> GetRelationshipAsync(string id, string type)
    {
        try
        {
            string endpoint = $"author/{id}";
            _logger.Debug("Getting {Type} relationship async via {Url}", type, _mangadexClient.BaseAddress + endpoint);

            using HttpResponseMessage response = await _mangadexClient.GetAsync(endpoint);
            response.EnsureSuccessStatusCode();

            using Stream stream = await response.Content.ReadAsStreamAsync();
            using JsonDocument json = await JsonDocument.ParseAsync(stream);

            JsonElement attributes = json.RootElement
                                         .GetProperty("data")
                                         .GetProperty("attributes");

            string name = attributes.GetProperty("name").GetString()!;
            string? bio = null;

            if (attributes.TryGetProperty("biography", out JsonElement bioElem) && bioElem.ValueKind == JsonValueKind.Object)
            {
                // Prefer English biography if available
                if (bioElem.TryGetProperty(PreferredBiographyLanguage, out JsonElement enBio))
                {
                    bio = enBio.GetString();
                }
                else
                {
                    // Get first available language entry
                    using JsonElement.ObjectEnumerator enumerator = bioElem.EnumerateObject();
                    if (enumerator.MoveNext())
                    {
                        bio = enumerator.Current.Value.GetString();
                    }
                }
            }

            return (name, string.IsNullOrWhiteSpace(bio) ? null : bio);
        }
        catch (HttpRequestException ex)
        {
            _logger.Error(ex, "MangaDex HTTP error while getting author for ID: {Id}", id);
        }
        catch (JsonException ex)
        {
            _logger.Error(ex, "MangaDex JSON parsing error for author ID: {Id}", id);
        }
        catch (Exception ex)
        {
            _logger.Error(ex, "MangaDex unexpected error for author ID: {Id}", id);
        }

        return (string.Empty, null);
    }

    /// <summary>
    /// Asynchronously builds lists of native and full author/artist names from a MangaDex relationship array.
    /// Matches names using regex patterns to separate native and full names when available.
    /// Skips duplicate names (case-insensitive).
    /// </summary>
    /// <param name="relationships">A <see cref="JsonElement"/> array from the MangaDex API, expected to contain relationship entries.</param>
    /// <param name="title">The title of the series, used for logging if author info is missing.</param>
    /// <returns>
    /// A tuple of <see cref="StringBuilder"/>s representing native and full staff names,
    /// or <c>null</c> if any author name could not be retrieved.
    /// </returns>
    public async Task<(StringBuilder FullStaff, StringBuilder NativeStaff)> GetStaffAsync(JsonElement[] relationships, string title)
    {
        StringBuilder nativeStaffBuilder = new();
        StringBuilder fullStaffBuilder = new();

        // Deduplicate author/artist entries by ID, joining types (e.g., "author & artist")
        Dictionary<string, string> authorTypeMap = [];
        foreach (JsonElement r in relationships)
        {
            if (r.TryGetProperty("type", out JsonElement typeElem) &&
                r.TryGetProperty("id", out JsonElement idElem) &&
                (typeElem.ValueEquals("author") || typeElem.ValueEquals("artist")) &&
                idElem.ValueKind == JsonValueKind.String)
            {
                string id = idElem.GetString()!;
                string type = typeElem.GetString()!;
                if (authorTypeMap.TryGetValue(id, out string? existing))
                {
                    if (!existing.Contains(type, StringComparison.Ordinal))
                    {
                        authorTypeMap[id] = $"{existing} & {type}";
                    }
                }
                else
                {
                    authorTypeMap[id] = type;
                }
            }
        }
        AuthorEntry[] authorEntries = [.. authorTypeMap.AsValueEnumerable().Select(static kvp => new AuthorEntry(kvp.Key, kvp.Value))];

        SemaphoreSlim semaphore = new(MaxConcurrentRequests);
        Task<(AuthorEntry Entry, string StaffNameRaw, string? Bio)>[] fetchTasks = [.. authorEntries.Select(async entry =>
        {
            await semaphore.WaitAsync();
            try
            {
                (string staffNameRaw, string? bio) = await GetRelationshipAsync(entry.Id, entry.Type);
                return (entry, staffNameRaw, bio);
            }
            finally
            {
                semaphore.Release();
            }
        })];

        (AuthorEntry Entry, string StaffNameRaw, string? Bio)[] results = await Task.WhenAll(fetchTasks);

        foreach ((AuthorEntry entry, string staffNameRaw, string? bio) in results)
        {
            if (string.IsNullOrWhiteSpace(staffNameRaw))
            {
                _logger.Warn("Unable to get MangaDex staff {Id} type {Type} for series {Title}", entry.Id, entry.Type, title);
                continue;
            }

            string staffName = StaffNameRegex().Replace(staffNameRaw, string.Empty).Trim();
            string nativeName = string.Empty;

            if (!string.IsNullOrWhiteSpace(bio))
            {
                Match match = NativeStaffRegex().Match(bio);
                if (match.Success)
                {
                    nativeName = match.Groups[1].Value.Trim();
                }
            }

            if (string.IsNullOrWhiteSpace(nativeName))
            {
                Match match = NativeStaffFallbackRegex().Match(staffNameRaw);
                if (match.Success)
                {
                    nativeName = match.Groups[1].Value.Trim();
                }
            }

            nativeStaffBuilder.Append(string.IsNullOrWhiteSpace(nativeName) ? staffName : nativeName).Append(StaffSeparator);
            fullStaffBuilder.Append(staffName).Append(StaffSeparator);
        }

        if (fullStaffBuilder.Length > _staffSeparatorLength)
        {
            fullStaffBuilder.Length -= _staffSeparatorLength;
        }

        if (nativeStaffBuilder.Length > _staffSeparatorLength)
        {
            nativeStaffBuilder.Length -= _staffSeparatorLength;
        }

        return (fullStaffBuilder, nativeStaffBuilder);
    }

    /// <summary>
    /// Asynchronously retrieves the cover image file name for a MangaDex series by its ID.
    /// Handles both single-object and array responses from the API.
    /// Logs and distinguishes between HTTP, JSON, and unexpected exceptions.
    /// </summary>
    /// <param name="id">The MangaDex cover ID used to query the cover endpoint.</param>
    /// <param name="mangaDexId">The MangaDex series ID the cover belongs to.</param>
    /// <param name="title">The series title, used for logging.</param>
    /// <returns>
    /// The cover image file name if available; otherwise, <c>null</c> if an error occurs or no data is returned.
    /// </returns>
    public async Task<string?> GetCoverLinkAsync(string? id, string? mangaDexId, string title)
    {
        if (id is null)
        {
            return null;
        }

        try
        {
            string endpoint = $"cover/{id}";
            _logger.Debug("Getting cover async from {Uri}", _mangadexClient.BaseAddress + endpoint);

            using HttpResponseMessage response = await _mangadexClient.GetAsync(endpoint);
            response.EnsureSuccessStatusCode();

            using Stream contentStream = await response.Content.ReadAsStreamAsync();
            using JsonDocument json = await JsonDocument.ParseAsync(contentStream);

            if (!json.RootElement.TryGetProperty("data", out JsonElement data))
            {
                _logger.Warn("MangaDex cover response missing 'data' for ID: {Id}", id);
                return null;
            }

            if (data.ValueKind == JsonValueKind.Array)
            {
                JsonElement first = data.EnumerateArray().FirstOrDefault();
                if (first.ValueKind == JsonValueKind.Object
                    && first.TryGetProperty("attributes", out JsonElement firstAttr)
                    && firstAttr.TryGetProperty("fileName", out JsonElement firstFile))
                {
                    string? fileName = firstFile.GetString();
                    if (fileName is null)
                    {
                        return null;
                    }

                    if (string.IsNullOrWhiteSpace(mangaDexId) && first.TryGetProperty("relationships", out JsonElement rels))
                    {
                        foreach (JsonElement rel in rels.EnumerateArray())
                        {
                            if (rel.TryGetProperty("type", out JsonElement relType) && relType.GetString() == "manga"
                                && rel.TryGetProperty("id", out JsonElement relId))
                            {
                                mangaDexId = relId.GetString();
                                break;
                            }
                        }
                    }

                    return @$"https://uploads.mangadex.org/covers/{mangaDexId}/{fileName}";
                }
                return null;
            }

            if (string.IsNullOrWhiteSpace(mangaDexId) && data.TryGetProperty("id", out JsonElement dataId))
            {
                mangaDexId = dataId.GetString();
            }

            string? coverImage = data.TryGetProperty("attributes", out JsonElement attrs)
                && attrs.TryGetProperty("fileName", out JsonElement fileEl)
                ? fileEl.GetString()
                : null;

            if (coverImage is null)
            {
                _logger.Warn("Unable to get MangaDex cover for {Title}", title);
                return null;
            }

            return @$"https://uploads.mangadex.org/covers/{mangaDexId}/{coverImage}";
        }
        catch (HttpRequestException ex)
        {
            _logger.Error(ex, "MangaDex HTTP error while getting cover for ID: {Id}", id);
        }
        catch (JsonException ex)
        {
            _logger.Error(ex, "MangaDex JSON parsing error for cover ID: {Id}", id);
        }
        catch (Exception ex)
        {
            _logger.Error(ex, "MangaDex unexpected error for cover ID: {Id}", id);
        }

        return null;
    }

    /// <summary>
    /// Determines whether the input string is a valid MangaDex UUID.
    /// </summary>
    /// <param name="input">The string to validate as a GUID.</param>
    /// <returns><c>true</c> if the input is a valid GUID; otherwise, <c>false</c>.</returns>
    public static bool IsMangaDexId(string input) => Guid.TryParse(input, out _);

    /// <summary>
    /// Determines if a series is considered digital or "invalid" based on specific keyword criteria across its titles.
    /// A series is deemed invalid if its English title contains "Digital", AND
    /// neither the user input nor its alternative English title contain
    /// "Digital", "Fan Colored", or "Official Colored" (case-insensitive).
    /// </summary>
    /// <param name="input">The user input used to search for the series.</param>
    /// <param name="englishTitle">The English title of the series.</param>
    /// <param name="englishAltTitle">An alternative English title for the series.</param>
    /// <returns>True if the series matches the invalid criteria; otherwise, false.</returns>
    public static bool IsSeriesDigital(string input, string englishTitle, string? englishAltTitle)
    {
        ReadOnlySpan<char> userInput = input;
        if (userInput.Contains("Digital", StringComparison.OrdinalIgnoreCase) ||
            userInput.Contains("Fan Colored", StringComparison.OrdinalIgnoreCase) ||
            userInput.Contains("Official Colored", StringComparison.OrdinalIgnoreCase))
        {
            _logger.Debug("User Input contains digital string");
            return true;
        }

        if (!string.IsNullOrWhiteSpace(englishTitle))
        {
            ReadOnlySpan<char> enTitleSpan = englishTitle.AsSpan();
            if (enTitleSpan.Contains("Digital", StringComparison.OrdinalIgnoreCase) ||
                enTitleSpan.Contains("Fan Colored", StringComparison.OrdinalIgnoreCase) ||
                enTitleSpan.Contains("Official Colored", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        if (!string.IsNullOrWhiteSpace(englishAltTitle))
            {
                ReadOnlySpan<char> alt = englishAltTitle;
                if (alt.Contains("Digital", StringComparison.OrdinalIgnoreCase) ||
                    alt.Contains("Fan Colored", StringComparison.OrdinalIgnoreCase) ||
                    alt.Contains("Official Colored", StringComparison.OrdinalIgnoreCase))
                {
                    _logger.Debug("English Alt Title contains digital dtring");
                    return true;
                }
            }

        return false;
    }

    /// <summary>
    /// Constructs a URI link for an anime/manga, prioritizing AniList if an 'al' ID is available,
    /// otherwise falling back to MangaDex using a provided ID or one from a data element.
    /// Handles missing JSON properties gracefully.
    /// </summary>
    /// <param name="attributesBlock">A JsonElement representing the attributes block, expected to contain 'links' property.</param>
    /// <param name="data">A JsonElement representing a data block, expected to contain an 'id' property as a fallback for MangaDex.</param>
    /// <param name="curMangaDexId">An optional existing MangaDex ID to prioritize as a fallback.</param>
    /// <returns>A Uri object for the anime/manga.</returns>
    /// <exception cref="ArgumentException">Thrown if no valid ID (AniList or MangaDex) can be determined.</exception>
    public static Uri ConstructMangaLink(JsonElement attributesBlock, JsonElement data, string? curMangaDexId)
    {
        // Attempt to get the AniList ID from attributesBlock.links.al
        if (attributesBlock.TryGetProperty("links", out JsonElement linksProp) &&
            linksProp.ValueKind == JsonValueKind.Object) // Ensure 'links' is an object
        {
            if (linksProp.TryGetProperty("al", out JsonElement alIdProp) &&
                alIdProp.ValueKind == JsonValueKind.String) // Ensure 'al' is a string
            {
                return new Uri($"https://anilist.co/manga/{alIdProp.GetString()}");
            }
        }

        // If curMangaDexId is null or empty, try to get from data.id
        if (string.IsNullOrWhiteSpace(curMangaDexId))
        {
            if (data.TryGetProperty("id", out JsonElement dataIdProp) &&
                dataIdProp.ValueKind == JsonValueKind.String) // Ensure 'id' is a string
            {
                return new Uri($"https://mangadex.org/title/{dataIdProp.GetString()}");
            }
            else
            {
                // Neither AniList nor MangaDex ID could be determined. This is an error.
                // Log and throw an exception, or return a default/null based on desired behavior.
                // _logger?.LogError("Failed to construct manga link: No valid AniList 'al' ID, 'curMangaDexId', or 'data.id' found.");
                throw new ArgumentException("Could not determine a valid Manga ID from provided data.");
            }
        }

        return new Uri($"https://mangadex.org/title/{curMangaDexId}");
    }

    /// <summary>
    /// Scans a MangaDex data array for a series whose English title or alternate English title is not considered "digital".
    /// Matches are checked against the provided user input <paramref name="input"/>.
    /// </summary>
    /// <param name="dataArray">The root <c>JsonElement</c> expected to be an array of series entries.</param>
    /// <param name="input">The user input title to evaluate for filtering.</param>
    /// <returns>The matching <c>JsonElement</c> representing the series, or <c>null</c> if no match is found.</returns>
    public static JsonElement TryFindValidMangaDexSeries(JsonElement dataArray, string input)
    {
        foreach (JsonElement series in dataArray.EnumerateArray())
        {
            if (!series.TryGetProperty("attributes", out JsonElement attributes))
            {
                continue;
            }

            string enTitle = attributes.TryGetProperty("title", out JsonElement titleObj) &&
                titleObj.TryGetProperty("en", out JsonElement enTitleElem)
                ? enTitleElem.GetString() ?? string.Empty
                : string.Empty;

            JsonElement altTitles = attributes.TryGetProperty("altTitles", out JsonElement altRaw) &&
                altRaw.ValueKind == JsonValueKind.Array
                ? altRaw
                : default;

            // Check if any alternate title matches the input
            bool altMatch = enTitle.Contains(input, StringComparison.OrdinalIgnoreCase);
            string? enAlt = null;
            if (!altMatch && altTitles.ValueKind == JsonValueKind.Array)
            {
                _logger.Debug("Checking alt titles for matching title input");
                foreach (JsonElement altEntry in altTitles.EnumerateArray())
                {
                    foreach (JsonProperty prop in altEntry.EnumerateObject())
                    {
                        string? altValue = prop.Value.GetString();
                        if (string.IsNullOrWhiteSpace(altValue))
                        {
                            continue;
                        }

                        if (prop.Name == "en")
                        {
                            enAlt = altValue;
                        }

                        if (altValue.Contains(input, StringComparison.OrdinalIgnoreCase))
                        {
                            altMatch = true;
                            break;
                        }
                    }

                    if (altMatch)
                    {
                        break;
                    }
                }
            }

            // Determine if this series is acceptable
            if (!IsSeriesDigital(input, enTitle, enAlt) && altMatch)
            {
                return series;
            }
            else
            {
                _logger.Debug("Series ({Input} | {EnTitle} | {EnAlt}) is digital only, skipping", input, enTitle, enAlt);
            }
        }

        _logger.Info("{Input} did not return any valid series from MangaDex", input);
        return default;
    }


    /// <summary>
    /// Attempts to locate the "altTitles" array from a MangaDex-style JSON structure.
    /// Searches through either:
    /// 1. A root array of objects with attributes.title["en"] or altTitles containing a match,
    /// 2. A root object with data.attributes.altTitles directly present.
    /// </summary>
    /// <param name="root">The root <see cref="JsonElement"/> to search in.</param>
    /// <param name="englishTitle">The English title to match against title["en"].</param>
    /// <param name="nativeTitle">The native title to match against altTitles.</param>
    /// <returns>The <c>altTitles</c> <see cref="JsonElement"/> if found; otherwise, <c>null</c>.</returns>
    private static JsonElement? FindAltTitlesElement(JsonElement root, string englishTitle, string nativeTitle)
    {
        if (root.ValueKind == JsonValueKind.Array)
        {
            foreach (JsonElement item in root.EnumerateArray())
            {
                if (!item.TryGetProperty("attributes", out JsonElement attrs))
                {
                    _logger.Debug("Skipping item: missing 'attributes'.");
                    continue;
                }

                // Check title["en"]
                if (attrs.TryGetProperty("title", out JsonElement titleObj) &&
                    titleObj.TryGetProperty("en", out JsonElement titleEn))
                {
                    string? titleValue = titleEn.GetString();
                    if (!string.IsNullOrWhiteSpace(titleValue))
                    {
                        _logger.Debug("Checking title[\"en\"] = \"{TitleValue}\" against \"{EnglishTitle}\"", titleValue, englishTitle);

                        if (string.Equals(titleValue, englishTitle, StringComparison.OrdinalIgnoreCase))
                        {
                            _logger.Debug("Match found in title[\"en\"]");
                            return attrs.TryGetProperty("altTitles", out JsonElement matchedAltTitles)
                                ? matchedAltTitles
                                : null;
                        }
                    }
                }
                else
                {
                    _logger.Debug("title[\"en\"] is missing or empty.");
                }

                // Check altTitles array
                if (attrs.TryGetProperty("altTitles", out JsonElement altTitles) &&
                    altTitles.ValueKind == JsonValueKind.Array)
                {
                    foreach (JsonElement altEntry in altTitles.EnumerateArray())
                    {
                        foreach (JsonProperty altProp in altEntry.EnumerateObject())
                        {
                            string? altValue = altProp.Value.GetString();
                            if (!string.IsNullOrWhiteSpace(altValue))
                            {
                                _logger.Debug("Checking altTitles[{AltPropName}] = \"{AltValue}\" against \"{NativeTitle}\"", altProp.Name, altValue, nativeTitle);

                                if (string.Equals(altValue, nativeTitle, StringComparison.OrdinalIgnoreCase))
                                {
                                    _logger.Debug("Match found in altTitles[{AltPropName}]", altProp.Name);
                                    return altTitles;
                                }
                            }
                        }
                    }
                }
                else
                {
                    _logger.Debug("altTitles is missing or not an array.");
                }
            }

            _logger.Debug("No matching title[\"en\"] or altTitles entry found in any array item.");
        }
        else if (root.ValueKind == JsonValueKind.Object &&
                 root.TryGetProperty("data", out JsonElement data) &&
                 data.TryGetProperty("attributes", out JsonElement attrs) &&
                 attrs.TryGetProperty("altTitles", out JsonElement altTitles) &&
                 altTitles.ValueKind == JsonValueKind.Array)
        {
            _logger.Debug("Found direct data.attributes.altTitles path in root object.");
            return altTitles;
        }

        return null;
    }

    /// <summary>
    /// Extracts alternative titles from a MangaDex-like JSON structure,
    /// de-duplicating entries by language code, ensuring only the first
    /// occurrence of each language's title is returned.
    /// </summary>
    /// <param name="root">The JsonElement representing the root of the MangaDex JSON data.</param>
    /// <param name="englishTitle">The English title already chosen for the series.</param>
    /// <param name="nativeTitle">The native title already chosen for the series.</param>
    /// <returns>An array of JsonElement, where each element is a unique alternative title object (e.g., {"en": "Title"}).
    /// Returns an empty array if no alternative titles are found or the structure is invalid.</returns>
    public static JsonElement[] GetAdditionalMangaDexTitleList(JsonElement root, string englishTitle, string nativeTitle)
    {
        JsonElement? altTitlesToProcess = FindAltTitlesElement(root, englishTitle, nativeTitle);

        if (altTitlesToProcess is null || altTitlesToProcess.Value.ValueKind != JsonValueKind.Array)
        {
            return [];
        }

        HashSet<string> seenLanguages = [];
        List<JsonElement> uniqueAltTitles = [];

        foreach (JsonElement altTitleObject in altTitlesToProcess.Value.EnumerateArray())
        {
            if (altTitleObject.ValueKind == JsonValueKind.Object)
            {
                foreach (JsonProperty property in altTitleObject.EnumerateObject())
                {
                    string languageCode = property.Name;
                    if (seenLanguages.Add(languageCode))
                    {
                        uniqueAltTitles.Add(altTitleObject);
                    }
                    break;
                }
            }
        }

        return [.. uniqueAltTitles];
    }

    /// <summary>
    /// Attempts to retrieve an alternative title for a specific country from a list of altTitles.
    /// </summary>
    /// <param name="country">The two-letter country code (e.g., "en", "ja", "ko").</param>
    /// <param name="altTitles">An array of JsonElement, where each element is an object
    /// representing an alternative title, with country codes as keys and titles as values
    /// (e.g., [{"en": "My Title"}, {"ja": "私のタイトル"}]).</param>
    /// <returns>The alternative title string if found for the specified country; otherwise, string.Empty.</returns>
    public static string? GetAltTitle(string country, JsonElement[] altTitles)
    {
        foreach (JsonElement altTitleEntry in altTitles)
        {
            // Check if the current altTitleEntry object has a property matching the 'country'
            if (altTitleEntry.ValueKind == JsonValueKind.Object &&
                altTitleEntry.TryGetProperty(country, out JsonElement specificCountryTitle))
            {
                // If the property exists and its value is a string, return it or null
                return specificCountryTitle.GetString();
            }
        }

        // If no matching alternative title for the specified country was found after checking all entries
        return null;
    }

    /// <summary>
    /// Attempts to retrieve an alternative title for a specific country from a list of altTitles.
    /// </summary>
    /// <param name="country">The two-letter country code (e.g., "en", "ja", "ko").</param>
    /// <param name="altTitles">An array of JsonElement, where each element is an object
    /// representing an alternative title, with country codes as keys and titles as values
    /// (e.g., [{"en": "My Title"}, {"ja": "私のタイトル"}]).</param>
    /// <param name="foundTitle">When this method returns, contains the alternative title string if found for the specified country;
    /// otherwise, contains null or string.Empty.</param>
    /// <returns>true if an alternative title was found for the specified country; otherwise, false.</returns>
    public static bool TryGetAltTitle(string country, JsonElement[] altTitles, out string? foundTitle)
    {
        foundTitle = null; // Initialize the out parameter to null

        foreach (JsonElement altTitleEntry in altTitles)
        {
            // Ensure the current element is an object and try to get the property for the country
            if (altTitleEntry.ValueKind == JsonValueKind.Object &&
                altTitleEntry.TryGetProperty(country, out JsonElement specificCountryTitle))
            {
                // If found, get the string value. GetString() returns null if the JSON value is null.
                foundTitle = specificCountryTitle.GetString()!;
                return true; // Success!
            }
        }

        return false;
    }

    /// <summary>
    /// Parses a set of genres from a MangaDex tag JSON array. Only tags with the group "genre"
    /// and a valid English name that maps to a known <see cref="SeriesGenre"/> enum are included.
    /// </summary>
    /// <param name="romajiTitle">The title of the series, used for logging when no genres are found.</param>
    /// <param name="attributes">The MangaDex attributes object containing the "tags" array.</param>
    /// <returns>A <see cref="HashSet{T}"/> of <see cref="SeriesGenre"/> values parsed from the input.</returns>
    public static HashSet<SeriesGenre> ParseGenreData(string romajiTitle, JsonElement attributes)
    {
        if(attributes.ValueKind != JsonValueKind.Object || 
            !attributes.TryGetProperty("tags", out JsonElement tags) || 
            tags.ValueKind != JsonValueKind.Array)
        {
            _logger.Info("No genre(s) returned for {Title} from MangaDex", romajiTitle);
            return [];
        }

        HashSet<SeriesGenre> genres = [];

        foreach (JsonElement tag in tags.EnumerateArray())
        {
            if (!tag.TryGetProperty("attributes", out JsonElement attr) ||
                !attr.TryGetProperty("group", out JsonElement group) ||
                group.ValueKind != JsonValueKind.String ||
                !group.GetString()!.Equals("genre", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            if (!attr.TryGetProperty("name", out JsonElement nameObj) ||
                !nameObj.TryGetProperty("en", out JsonElement enName) ||
                enName.ValueKind != JsonValueKind.String)
            {
                continue;
            }

            if (TryParse(enName.GetString()!, out SeriesGenre genre))
            {
                genres.Add(genre);
            }
        }

        return genres;
    }

    /// <summary>
    /// Cleans a MangaDex series description by removing awards, links, and normalizing quotes.
    /// </summary>
    /// <param name="seriesDescription">The raw description text from MangaDex.</param>
    /// <returns>A cleaned plain-text description.</returns>
    public static string ParseDescription(string seriesDescription)
    {
        ReadOnlySpan<char> span = seriesDescription.AsSpan();

        if (!span.Contains("***Won", StringComparison.OrdinalIgnoreCase) &&
            !span.Contains("- Winner", StringComparison.OrdinalIgnoreCase) &&
            !span.Contains("**Links:**", StringComparison.OrdinalIgnoreCase) &&
            !span.Contains("Wikipedia", StringComparison.OrdinalIgnoreCase) &&
            !span.Contains("Official", StringComparison.OrdinalIgnoreCase) &&
            !span.Contains("MangaPlus:", StringComparison.OrdinalIgnoreCase) &&
            !span.Contains("---", StringComparison.OrdinalIgnoreCase) &&
            !span.Contains("___", StringComparison.OrdinalIgnoreCase) &&
            !span.Contains("\r\n \r\n", StringComparison.OrdinalIgnoreCase))
        {
            string cleaned = ExtensionMethods.NormalizeQuotes(seriesDescription.TrimEnd('\n')).Trim();
            if (cleaned.Contains("\n\n\n", StringComparison.Ordinal))
            {
                cleaned = ExcessNewlinesRegex().Replace(cleaned, "\n\n");
            }
            return cleaned;
        }

        string collapsed = ExtensionMethods.NormalizeQuotes(MangaDexDescCleanupRegex().Replace(seriesDescription, string.Empty)).Trim();
        if (collapsed.Contains("\n\n\n", StringComparison.Ordinal))
        {
            collapsed = ExcessNewlinesRegex().Replace(collapsed, "\n\n");
        }
        return collapsed;
    }

    private readonly struct AuthorEntry(string id, string type)
    {
        public readonly string Id = id;
        public readonly string Type = type;
    }
}
