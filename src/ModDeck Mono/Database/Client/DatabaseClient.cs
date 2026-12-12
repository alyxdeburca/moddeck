using ArisenStudio.Constants;
using ArisenStudio.Extensions;
using ArisenStudio.Models.Dashboard;
using ArisenStudio.Models.Database;
using ArisenStudio.Models.GameData.XBOX;
using Newtonsoft.Json;
using System;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Threading.Tasks;
using System.Collections.Generic;

namespace ArisenStudio.Database
{
    /// <summary>
    /// The overall limit for one <see cref="DatabaseClient.InitializeAsync"/> load (all files together). Each request keeps its own
    /// 30 s client timeout; this stops the sequential load from running for minutes when a host is slow. Pure: the clock is
    /// passed in, so no request is made and no time is read here.
    /// </summary>
    internal static class CatalogueDeadline
    {
        internal static readonly TimeSpan Limit = TimeSpan.FromSeconds(30);

        internal static bool HasPassed(DateTime startedUtc, DateTime nowUtc)
        {
            return nowUtc - startedUtc >= Limit;
        }

        internal static TimeSpan Remaining(DateTime startedUtc, DateTime nowUtc)
        {
            TimeSpan left = Limit - (nowUtc - startedUtc);
            return left > TimeSpan.Zero ? left : TimeSpan.Zero;
        }
    }

    public class DatabaseClient
    {
        /// <summary>
        /// Contains announcements.
        /// </summary>
        public AnnouncementsData Announcements { get; private set; }

        /// <summary>
        /// Contains favorite mods.
        /// </summary>
        public FavoriteGamesData FavoriteGames { get; private set; }

        /// <summary>
        /// Contains favorite mods.
        /// </summary>
        public FavoriteModsData FavoriteMods { get; private set; }

        /// <summary>
        /// Contains the Categories from the database.
        /// </summary>
        public CategoriesData CategoriesData { get; private set; }

        /// <summary>
        /// Contains the Game Mods for PS3.
        /// </summary>
        public ModsData GameModsPS3 { get; private set; }

        /// <summary>
        /// Contains the homebrew for PS3.
        /// </summary>
        public ModsData HomebrewPS3 { get; private set; }

        /// <summary>
        /// Contains the resources for PS3.
        /// </summary>
        public ModsData ResourcesPS3 { get; private set; }

        /// <summary>
        /// Contains PS3 Games in PKG format.
        /// </summary>
        public PackagesData GamesPS3 { get; private set; }

        /// <summary>
        /// Contains PS3 DLCs in PKG format.
        /// </summary>
        public PackagesData DemosPS3 { get; private set; }

        /// <summary>
        /// Contains PS3 DLCs in PKG format.
        /// </summary>
        public PackagesData DLCsPS3 { get; private set; }

        /// <summary>
        /// Contains PS3 Avatars in PKG format.
        /// </summary>
        public PackagesData AvatarsPS3 { get; private set; }

        /// <summary>
        /// Contains PS3 Avatars in PKG format.
        /// </summary>
        public PackagesData ThemesPS3 { get; private set; }

        /// <summary>
        /// Contains the game cheats for PS3.
        /// </summary>
        //public GameCheatsData GameCheatsPS3 { get; private set; }

        /// <summary>
        /// Contains the game cheats for PS3.
        /// </summary>
        public GamesDataPS3 GamesDataPS3 { get; private set; }

        /// <summary>
        /// Contains the mods from the Xbox database.
        /// </summary>
        public ModsData GameModsX360 { get; private set; }

        /// <summary>
        /// Contains the mods from the Xbox database.
        /// </summary>
        public ModsData HomebrewX360 { get; private set; }

        /// <summary>
        /// Contains the trainers from the Xbox database.
        /// </summary>
        public TrainersData TrainersX360 { get; private set; }

        /// <summary>
        /// Contains the homebrew from the PS4 database.
        /// </summary>
        public AppsData HomebrewPS4 { get; private set; }

        /// <summary>
        /// Contains the game saves for both platforms.
        /// </summary>
        public GameSavesData GameSaves { get; private set; }

        /// <summary>
        /// Contains the game cheats for Xbox 360.
        /// </summary>
        public GamePatchesData GamePatchesX360 { get; private set; }

        /// <summary>
        /// Contains the Xbox 360 Games Title IDs.
        /// </summary>
        public GameTitleIds TitleIdsX360 { get; private set; }

        /// <summary>
        /// Stores database files in memory and then locally.
        /// </summary>
        private readonly SimpleCache<CategoriesData> _categoriesCache;
        private readonly SimpleCache<ModsData> _gameModsCachePS3;
        private readonly SimpleCache<ModsData> _homebrewCachePS3;
        private readonly SimpleCache<ModsData> _resourcesCachePS3;
        private readonly SimpleCache<GameCheatsData> _gameCheatsCachePS3;
        private readonly SimpleCache<GamesDataPS3> _gamesCachePS3;
        private readonly SimpleCache<ModsData> _gameModsCacheX360;
        private readonly SimpleCache<ModsData> _homebrewCacheX360;
        private readonly SimpleCache<TrainersData> _trainersCacheX360;
        private readonly SimpleCache<AppsData> _homebrewCachePS4;
        private readonly SimpleCache<PackagesData> _gamePackagesCachePS3;
        private readonly SimpleCache<PackagesData> _demoPackagesCachePS3;
        private readonly SimpleCache<PackagesData> _avatarPackagesCachePS3;
        private readonly SimpleCache<PackagesData> _dlcPackagesCachePS3;
        private readonly SimpleCache<PackagesData> _themePackagesCachePS3;
        private readonly SimpleCache<GameSavesData> _gameSavesCache;
        private readonly SimpleCache<GameTitleIds> _titleIdsCacheX360;
        private readonly SimpleCache<FavoriteGamesData> _favoriteGamesCache;
        private readonly SimpleCache<FavoriteModsData> _favoriteModsCache;

        private readonly HttpClient _httpClient;
        private readonly bool _allowRemote;

        /// <summary>
        /// Fetch the database files hosted in our GitHub repo.
        /// </summary>
        public DatabaseClient() : this(true)
        {
        }

        /// <summary>
        /// Creates the client. With allowRemote false no request is made: every file is read from the local cache.
        /// </summary>
        /// <param name="allowRemote">True to download and refresh the files from the database server.</param>
        public DatabaseClient(bool allowRemote)
        {
            _allowRemote = allowRemote;
            _favoriteGamesCache = new SimpleCache<FavoriteGamesData>("favoriteGames.json");
            _favoriteModsCache = new SimpleCache<FavoriteModsData>("favoriteMods.json");
            _categoriesCache = new SimpleCache<CategoriesData>("categories.json");

            _gameModsCachePS3 = new SimpleCache<ModsData>("gameModsPS3.json");
            _homebrewCachePS3 = new SimpleCache<ModsData>("homebrewPS3.json");
            _resourcesCachePS3 = new SimpleCache<ModsData>("resourcesPS3.json");
            _gameCheatsCachePS3 = new SimpleCache<GameCheatsData>("gameCheatsPS3.json");
            _gamesCachePS3 = new SimpleCache<GamesDataPS3>("gamesDataPS3.json");

            _gamePackagesCachePS3 = new SimpleCache<PackagesData>("packagesGamesPS3.json");
            _demoPackagesCachePS3 = new SimpleCache<PackagesData>("packagesDemosPS3.json");
            _avatarPackagesCachePS3 = new SimpleCache<PackagesData>("packagesAvatarsPS3.json");
            _dlcPackagesCachePS3 = new SimpleCache<PackagesData>("packagesDlcPS3.json");
            _themePackagesCachePS3 = new SimpleCache<PackagesData>("packagesThemesPS3.json");

            _gameModsCacheX360 = new SimpleCache<ModsData>("gameModsX360.json");
            _homebrewCacheX360 = new SimpleCache<ModsData>("homebrewX360.json");
            _trainersCacheX360 = new SimpleCache<TrainersData>("trainersX360.json");
            _titleIdsCacheX360 = new SimpleCache<GameTitleIds>("gameTitleIdsX360.json");

            _homebrewCachePS4 = new SimpleCache<AppsData>("homebrewPS4.json");

            _gameSavesCache = new SimpleCache<GameSavesData>("gameSaves.json");

            _httpClient = HttpExtensions.CreateStrictHttpClient(TimeSpan.FromSeconds(30));
            _httpClient.DefaultRequestHeaders.UserAgent.ParseAdd("ArisenStudio-Database");
        }

        /// <summary>
        /// Returns the data for a database file, cached on disk with its ETag and Last-Modified values.
        /// A refresh reads the body of the 200 OK conditional GET, so each file is downloaded once (D-141).
        /// With allowRemote false, only the cached copy is used and no request is made (offline start, D-62).
        /// </summary>
        /// <typeparam name="T">The cached data type.</typeparam>
        /// <param name="cache">The cache that holds the data and its metadata.</param>
        /// <param name="cacheKey">The cache key.</param>
        /// <param name="filePath">The path under https://db.arisen.studio/data/.</param>
        /// <param name="parseBody">Turns the downloaded text into the data.</param>
        /// <returns>The new or cached data. The default value when offline and nothing is cached.</returns>
        public async Task<T> GetFromCacheOrFetchAsync<T>(SimpleCache<T> cache, string cacheKey, string filePath, Func<string, T> parseBody)
        {
            string fileUrl = $"https://db.arisen.studio/data/{filePath}";

            // Try to get the cached data and its metadata
            if (cache.TryGetValue(cacheKey, out var cachedData, out var cacheMetadata))
            {
                if (!_allowRemote)
                {
                    return cachedData;
                }

                // Extract the ETag or Last-Modified value from the cache metadata
                var eTag = cacheMetadata?.ETag;
                var lastModified = cacheMetadata?.LastModified;

                var request = new HttpRequestMessage(HttpMethod.Get, fileUrl);

                // Add the If-None-Match or If-Modified-Since header based on cached metadata
                if (!string.IsNullOrEmpty(eTag))
                {
                    // Ensure tag is quoted
                    if (!eTag.StartsWith("\""))
                    {
                        eTag = "\"" + eTag + "\"";
                    }

                    request.Headers.IfNoneMatch.Add(new System.Net.Http.Headers.EntityTagHeaderValue(eTag));
                }
                else if (lastModified.HasValue)
                {
                    request.Headers.IfModifiedSince = lastModified.Value;
                }

                HttpResponseMessage response;
                try
                {
                    response = await _httpClient.SendAsync(request);
                }
                catch (TaskCanceledException)
                {
                    // Network timed out or request cancelled - fallback to cached data
                    return cachedData;
                }
                catch (HttpRequestException)
                {
                    // Network error - fallback to cached data
                    return cachedData;
                }

                // 304 Not Modified, other non-success statuses and no response keep the cached data.
                // 200 gives the new data from its body. Other 2xx statuses fetch the file again.
                RefreshStep step = RefreshStatusRule.Decide(response, true);
                if (step == RefreshStep.ReturnCached)
                {
                    return cachedData;
                }

                try
                {
                    T newData = step == RefreshStep.UseResponseBody
                        ? parseBody(await response.Content.ReadAsStringAsync())
                        : parseBody(await _httpClient.GetStringAsync(fileUrl));

                    cache.Add(cacheKey, newData, new CacheMetadata
                    {
                        ETag = response.Headers.ETag?.Tag,
                        LastModified = response.Content.Headers.LastModified
                    });

                    return newData;
                }
                catch (TaskCanceledException)
                {
                    // If fetching the content failed, keep using cached data
                    return cachedData;
                }
                catch (HttpRequestException)
                {
                    return cachedData;
                }
                catch
                {
                    return cachedData;
                }
            }

            // Nothing cached and no remote allowed: no request is made.
            if (!_allowRemote)
            {
                return default(T);
            }

            // Nothing cached: one request. Its body is the data and its headers are the cache metadata (D-141).
            // A network or HTTP error throws, as the old GetStringAsync call did.
            using (HttpResponseMessage response = await _httpClient.GetAsync(fileUrl))
            {
                response.EnsureSuccessStatusCode();
                T data = parseBody(await response.Content.ReadAsStringAsync());

                CacheMetadata metadata = new CacheMetadata
                {
                    ETag = response.Headers.ETag?.Tag,
                    LastModified = response.Content.Headers.LastModified
                };

                try
                {
                    cache.Add(cacheKey, data, metadata);
                }
                catch
                {
                    // If caching with metadata fails, still cache the data without metadata
                    cache.Add(cacheKey, data, new CacheMetadata
                    {
                        ETag = null,
                        LastModified = null
                    });
                }

                return data;
            }
        }

        /// <summary>
        /// Initialization of the class.
        /// </summary>
        /// <param name="allowRemote">False: read the cached files only, with no request (offline start, D-62).</param>
        /// <returns> instance of the class. </returns>
        public static async Task<DatabaseClient> InitializeAsync(bool allowRemote)
        {
            DatabaseClient fetcher = new(allowRemote);

            // One overall limit for the whole load (CatalogueDeadline). A file that has not arrived when the limit passes is reported
            // as failed (null) and the files already loaded are kept. Every failure is logged; none is dropped silently.
            DateTime started = DateTime.UtcNow;

            // Helper to safely fetch and return default on failure
            async Task<T> SafeFetch<T>(Func<Task<T>> func)
            {
                if (CatalogueDeadline.HasPassed(started, DateTime.UtcNow))
                {
                    ArisenStudio.Runtime.AppBootstrapper.LogError(new TimeoutException("The catalogue load passed its 30 second limit."), "A catalogue file was skipped.");
                    return default(T);
                }

                try
                {
                    Task<T> work = func();
                    Task ended = await Task.WhenAny(work, Task.Delay(CatalogueDeadline.Remaining(started, DateTime.UtcNow)));

                    if (ended != work)
                    {
                        // Still running after the limit: reported as failed. Its late fault is observed here so it is not unobserved.
                        _ = work.ContinueWith(t => { _ = t.Exception; }, TaskContinuationOptions.OnlyOnFaulted);
                        ArisenStudio.Runtime.AppBootstrapper.LogError(new TimeoutException("The catalogue load passed its 30 second limit."), "A catalogue file did not arrive in time and was skipped.");
                        return default(T);
                    }

                    return await work;
                }
                catch (Exception ex)
                {
                    ArisenStudio.Runtime.AppBootstrapper.LogError(ex, "A catalogue file could not be loaded and was skipped.");
                    return default(T);
                }
            }

            DatabaseClient data = new(allowRemote);

            data.FavoriteGames = await SafeFetch(() => fetcher.GetFavoriteGames());
            data.FavoriteMods = await SafeFetch(() => fetcher.GetFavoriteMods());
            data.CategoriesData = await SafeFetch(() => fetcher.GetCategories());
            data.GameModsPS3 = await SafeFetch(() => fetcher.GetGameModsPS3());
            data.HomebrewPS3 = await SafeFetch(() => fetcher.GetHomebrewPS3());
            data.ResourcesPS3 = await SafeFetch(() => fetcher.GetResourcesPS3());
            data.GameModsX360 = await SafeFetch(() => fetcher.GetGameModsX360());
            data.HomebrewX360 = await SafeFetch(() => fetcher.GetHomebrewX360());
            data.TrainersX360 = await SafeFetch(() => fetcher.GetTrainersX360());
            data.HomebrewPS4 = await SafeFetch(() => fetcher.GetHomebrewPS4());
            data.GamesPS3 = await SafeFetch(() => fetcher.GetGamesPkgsPS3());
            data.DemosPS3 = await SafeFetch(() => fetcher.GetDemosPkgsPS3());
            data.DLCsPS3 = await SafeFetch(() => fetcher.GetDLCsPkgsPS3());
            data.AvatarsPS3 = await SafeFetch(() => fetcher.GetAvatarsPkgsPS3());
            data.ThemesPS3 = await SafeFetch(() => fetcher.GetThemesPkgsPS3());
            data.GameSaves = await SafeFetch(() => fetcher.GetGameSaves());
            //data.GameCheatsPS3 = await SafeFetch(() => fetcher.GetGameCheats());
            data.GamesDataPS3 = await SafeFetch(() => fetcher.GetGamesPS3());
            data.TitleIdsX360 = await SafeFetch(() => fetcher.TitleIds);

            // Ensure categories list is non-null and ordered
            if (data.CategoriesData != null && data.CategoriesData.Categories != null)
            {
                data.CategoriesData.Categories = data.CategoriesData.Categories.OrderBy(o => o.Title).ToList();
            }
            else if (data.CategoriesData == null)
            {
                //data.CategoriesData = new CategoriesData { Categories = new List<CategoryData>() };
                throw new Exception("Failed to load categories data from the database.");
            }

            return data;
        }

        /// <summary>
        /// Fetch the Announcements data either from cache or the source file.
        /// </summary>
        /// <returns></returns>
        public async Task<AnnouncementsData> GetAnnouncements()
        {
            if (!_allowRemote)
            {
                return null;
            }

            // The file is cp1252 or UTF-8 (Q-119, Q-122): decode the bytes through AnnouncementsText, not GetStringAsync.
            byte[] bytes = await _httpClient.GetByteArrayAsync(Urls.AnnouncementsData);
            string response = ArisenStudio.Services.Adapters.AnnouncementsText.Decode(bytes);
            return JsonConvert.DeserializeObject<AnnouncementsData>(response);
        }

        /// <summary>
        /// Fetch the current Favorite Games data either from cache or the source file.
        /// </summary>
        /// <returns> ModsData </returns>
        public Task<FavoriteGamesData> GetFavoriteGames()
        {
            return GetFromCacheOrFetchAsync(_favoriteGamesCache, "favoriteGames", "favorite-games.json", json => JsonConvert.DeserializeObject<FavoriteGamesData>(json));
        }

        /// <summary>
        /// Fetch the current Favorite Mods data either from cache or the source file.
        /// </summary>
        /// <returns> ModsData </returns>
        public Task<FavoriteModsData> GetFavoriteMods()
        {
            return GetFromCacheOrFetchAsync(_favoriteModsCache, "favoriteMods", "favorite-mods.json", json => JsonConvert.DeserializeObject<FavoriteModsData>(json));
        }

        /// <summary>
        /// Fetch the Categories data either from cache or the source file.
        /// </summary>
        /// <returns></returns>
        public Task<CategoriesData> GetCategories()
        {
            return GetFromCacheOrFetchAsync(_categoriesCache, "categories", "categories.json", json => JsonConvert.DeserializeObject<CategoriesData>(json));
        }

        /// <summary>
        /// Fetch the Game Mods data either from cache or the source file.
        /// </summary>
        /// <returns></returns>
        public Task<ModsData> GetGameModsPS3()
        {
            return GetFromCacheOrFetchAsync(_gameModsCachePS3, "gameModsPS3", "ps3/game-mods.json", json => JsonConvert.DeserializeObject<ModsData>(json));
        }

        /// <summary>
        /// Fetch the Homebrew data either from cache or the source file.
        /// </summary>
        /// <returns></returns>
        private Task<ModsData> GetHomebrewPS3()
        {
            return GetFromCacheOrFetchAsync(_homebrewCachePS3, "homebrewPS3", "ps3/homebrew.json", json => JsonConvert.DeserializeObject<ModsData>(json));
        }
        
        /// <summary>
        /// Fetch the Resources data either from cache or the source file.
        /// </summary>
        /// <returns></returns>
        private Task<ModsData> GetResourcesPS3()
        {
            return GetFromCacheOrFetchAsync(_resourcesCachePS3, "resourcesPS3", "ps3/resources.json", json => JsonConvert.DeserializeObject<ModsData>(json));
        }

        private static int pkgId = 0;

        /// <summary>
        /// Fetch the Game Packages data either from cache or the source file.
        /// </summary>
        /// <returns> ModsData </returns>
        private Task<PackagesData> GetGamesPkgsPS3()
        {
            return GetFromCacheOrFetchAsync(_gamePackagesCachePS3, "gamesPkgsPS3", "ps3/packages/games.json", json =>
        {
            PackagesData games = JsonConvert.DeserializeObject<PackagesData>(json);

            foreach (PackageItemData package in games.Packages)
            {
                package.Id = pkgId++;
            }

            return games;
        });
        }

        /// <summary>
        /// Fetch the Demo Packages data either from cache or the source file.
        /// </summary>
        /// <returns> ModsData </returns>
        private Task<PackagesData> GetDemosPkgsPS3()
        {
            return GetFromCacheOrFetchAsync(_demoPackagesCachePS3, "demosPkgsPS3", "ps3/packages/demos.json", json =>
        {
            PackagesData demos = JsonConvert.DeserializeObject<PackagesData>(json);

            foreach (PackageItemData package in demos.Packages)
            {
                package.Id = pkgId++;
            }

            return demos;
        });
        }

        /// <summary>
        /// Fetch the DLC Packages data either from cache or the source file.
        /// </summary>
        /// <returns> ModsData </returns>
        private Task<PackagesData> GetDLCsPkgsPS3()
        {
            return GetFromCacheOrFetchAsync(_dlcPackagesCachePS3, "DLCsPkgsPS3", "ps3/packages/dlcs.json", json =>
        {
            PackagesData dlcs = JsonConvert.DeserializeObject<PackagesData>(json);

            foreach (PackageItemData package in dlcs.Packages)
            {
                package.Id = pkgId++;
            }

            return dlcs;
        });
        }

        /// <summary>
        /// Fetch the Avatar Packages data either from cache or the source file.
        /// </summary>
        /// <returns> ModsData </returns>
        private Task<PackagesData> GetAvatarsPkgsPS3()
        {
            return GetFromCacheOrFetchAsync(_avatarPackagesCachePS3, "avatarsPkgsPS3", "ps3/packages/avatars.json", json =>
        {
            PackagesData avatars = JsonConvert.DeserializeObject<PackagesData>(json);

            foreach (PackageItemData package in avatars.Packages)
            {
                package.Id = pkgId++;
            }

            return avatars;
        });
        }

        /// <summary>
        /// Fetch the Theme Packages data either from cache or the source file.
        /// </summary>
        /// <returns> ModsData </returns>
        private Task<PackagesData> GetThemesPkgsPS3()
        {
            return GetFromCacheOrFetchAsync(_themePackagesCachePS3, "themesPkgsPS3", "ps3/packages/themes.json", json =>
        {
            PackagesData themes = JsonConvert.DeserializeObject<PackagesData>(json);

            foreach (PackageItemData package in themes.Packages)
            {
                package.Id = pkgId++;
            }

            return themes;
        });
        }

        /// <summary>
        /// 
        /// </summary>
        /// <returns></returns>
        public Task<GamesDataPS3> GetGamesPS3()
        {
            return GetFromCacheOrFetchAsync(_gamesCachePS3, "gamesPS3", "ps3/cheats/games.json", json => JsonConvert.DeserializeObject<GamesDataPS3>(json));
        }

        public async Task<GameCheatsData> GetGameCheatsPS3(string fileName)
        {
            string response = await _httpClient.GetStringAsync(Urls.GamesCheatsBasePS3 + fileName);
            return JsonConvert.DeserializeObject<GameCheatsData>(response);
        }

        /// <summary>
        /// Fetch the Applications data either from cache or the source file.
        /// </summary>
        /// <returns> ModsData </returns>
        public Task<AppsData> GetHomebrewPS4()
        {
            return GetFromCacheOrFetchAsync(_homebrewCachePS4, "homebrewPS4", "ps4/homebrew.json", json => JsonConvert.DeserializeObject<AppsData>(json));
        }

        /// <summary>
        /// Fetch the Plugins data either from cache or the source file.
        /// </summary>
        /// <returns> ModsData </returns>
        public Task<ModsData> GetGameModsX360()
        {
            return GetFromCacheOrFetchAsync(_gameModsCacheX360, "gameModsXB360", "xbox360/game-mods.json", json => JsonConvert.DeserializeObject<ModsData>(json));
        }

        /// <summary>
        /// Fetch the Plugins data either from cache or the source file.
        /// </summary>
        /// <returns> ModsData </returns>
        public Task<ModsData> GetHomebrewX360()
        {
            return GetFromCacheOrFetchAsync(_homebrewCacheX360, "homebrewXB360", "xbox360/homebrew.json", json => JsonConvert.DeserializeObject<ModsData>(json));
        }

        /// <summary>
        /// Fetch the Plugins data either from cache or the source file.
        /// </summary>
        /// <returns> ModsData </returns>
        public Task<TrainersData> GetTrainersX360()
        {
            return GetFromCacheOrFetchAsync(_trainersCacheX360, "trainersX360", "xbox360/trainers.json", json => JsonConvert.DeserializeObject<TrainersData>(json));
        }

        /// <summary>
        /// Fetch the Game Saves data either from cache or the source file.
        /// </summary>
        /// <returns> ModsData </returns>
        public Task<GameSavesData> GetGameSaves()
        {
            return GetFromCacheOrFetchAsync(_gameSavesCache, "gameSaves", "game-saves.json", json => JsonConvert.DeserializeObject<GameSavesData>(json));
        }

        /// <summary>
        /// Fetch the Game Cheats data either from cache or the source file.
        /// </summary>
        /// <returns> ModsData </returns>
        public Task<GameCheatsData> GetGameCheats()
        {
            return GetFromCacheOrFetchAsync(_gameCheatsCachePS3, "gameCheatsPS3", "ps3/game-cheats.json", json => JsonConvert.DeserializeObject<GameCheatsData>(json));
        }

        /// <summary>
        /// Fetch the Game Title Ids data either from cache or the source file.
        /// </summary>
        /// <returns> ModsData </returns>
        public Task<GameTitleIds> TitleIds => GetFromCacheOrFetchAsync(_titleIdsCacheX360, "gameTitleIdsX360", "xbox360/titleids.json", json => JsonConvert.DeserializeObject<GameTitleIds>(json));

        /// <summary>
        /// Get specific package matching the Category and Url.
        /// </summary>
        /// <param name="category"></param>
        /// <param name="url"></param>
        /// <returns></returns>
        public PackageItemData GetPackage(string category, string url)
        {
            switch (category)
            {
                case "Games":
                    {
                        foreach (PackageItemData package in GamesPS3.Packages.Where(package => package.Url == url))
                        {
                            return package;
                        }

                        break;
                    }
                case "Demos":
                    {
                        foreach (PackageItemData package in DemosPS3.Packages.Where(package => package.Url == url))
                        {
                            return package;
                        }

                        break;
                    }
                case "DLCs":
                    {
                        foreach (PackageItemData package in DLCsPS3.Packages.Where(package => package.Url == url))
                        {
                            return package;
                        }

                        break;
                    }
                case "Avatars":
                    {
                        foreach (PackageItemData package in AvatarsPS3.Packages.Where(package => package.Url == url))
                        {
                            return package;
                        }

                        break;
                    }
                case "Themes":
                    {
                        foreach (PackageItemData package in ThemesPS3.Packages.Where(package => package.Url == url))
                        {
                            return package;
                        }

                        break;
                    }

                default:
                    break;
            }

            return null;
        }

        public int PackagesCount()
        {
            int count = 0;

            count += GamesPS3.Packages.Count;
            count += DemosPS3.Packages.Count;
            count += DLCsPS3.Packages.Count;
            count += AvatarsPS3.Packages.Count;
            count += ThemesPS3.Packages.Count;

            return count;
        }

        public int TrainersCount()
        {
            return (from game in TrainersX360.Library
                    from trainer in game.Trainers
                    select game).Count();
        }

        public ModItemData GetModItem(Platform platform, CategoryType categoryType, int modId)
        {
            if (platform == Platform.PS3 && categoryType == CategoryType.Game)
            {
                return GameModsPS3.GetModById(platform, modId);
            }
            else if (platform == Platform.PS3 && categoryType == CategoryType.Homebrew)
            {
                return HomebrewPS3.GetModById(platform, modId);
            }
            else if (platform == Platform.PS3 && categoryType == CategoryType.Resource)
            {
                return ResourcesPS3.GetModById(platform, modId);
            }
            else if (platform == Platform.XBOX360 && categoryType == CategoryType.Game)
            {
                return GameModsX360.GetModById(platform, modId);
            }
            else if (platform == Platform.XBOX360 && categoryType == CategoryType.Homebrew)
            {
                return HomebrewX360.GetModById(platform, modId);
            }
            else
            {
                return null;
            }
        }

        public AppItemData GetAppItem(CategoryType categoryType, int modId)
        {
            if (categoryType == CategoryType.Homebrew)
            {
                return HomebrewPS4.GetModById(modId);
            }
            else if (categoryType == CategoryType.Game)
            {
                return HomebrewPS4.GetModById(modId);
            }
            else
            {
                return null;
            }
        }
    }
}