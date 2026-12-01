using SkytearHorde.Business.Extensions;
using SkytearHorde.Business.Services.Search;
using SkytearHorde.Business.Services.Site;
using SkytearHorde.Entities.Generated;
using SkytearHorde.Entities.Models.Business;
using SkytearHorde.Entities.Models.Business.Config;
using Umbraco.Cms.Core.Cache;
using Umbraco.Cms.Core.Models.PublishedContent;
using Umbraco.Cms.Core.Web;
using Umbraco.Extensions;

namespace SkytearHorde.Business.Services
{
    public class SettingsService
    {
        private const string SiteSettingsCacheKeyPrefix = "GetSiteSettings_";

        private readonly IUmbracoContextFactory _umbracoContextFactory;
        private readonly ISiteService _siteService;
        private readonly IAppPolicyCache _cache;

        public SettingsService(IUmbracoContextFactory umbracoContextFactory, ISiteService siteService, AppCaches appCaches)
        {
            _umbracoContextFactory = umbracoContextFactory;
            _siteService = siteService;
            _cache = appCaches.RuntimeCache;
        }

        public SiteSettingsConfig GetSiteSettings()
        {
            var root = _siteService.GetRoot();
            return _cache.GetCacheItem($"{SiteSettingsCacheKeyPrefix}{root.Id}", () =>
            {
                using var ctx = _umbracoContextFactory.EnsureUmbracoContext();
                var settings = root.FirstChild<Settings>()?.FirstChild<SiteSettings>();
                if (settings is null) return new SiteSettingsConfig() { MainColor = "#ffffff", HoverMainColor = "#f0f0f0", BorderColor = "#000000", SiteName = "", NavigationLogoUrl = "", ShowLogin = false, TextColorWhite = false, FooterText = "", DeckRenderConfig = new DeckRenderConfig() };

                var deckRenderConfig = new DeckRenderConfig
                {
                    LandscapeTypes = settings.LandscapeTypes?.ToArray() ?? [],
                    BackImageTypes = settings.BackimageTypes?.ToArray() ?? [],
                    TypeAttribute = settings.TypeAttribute?.Name,
                    CostAttribute = settings.CostAttribute?.Name,
                    AspectAttribute = settings.AspectAttribute?.Name,
                    AspectColors = settings.AspectColors.ToItems<AspectColor>().ToDictionary(it => it.AspectName!, it => it.Color!),
                    ArtCrops = settings.ArtCrops.ToItems<ArtCrop>().Select(it =>
                    {
                        var coordinates = it.Coordinates!.Split(',').Select(it => double.Parse(it)).ToArray();
                        return new ArtCropModel
                        {
                            TypeValue = it.TypeName,
                            Left = coordinates[0],
                            Top = coordinates[1],
                            Right = coordinates[2],
                            Bottom = coordinates[3]
                        };
                    }).ToArray()
                };

                return new SiteSettingsConfig
                {
                    MainColor = settings.MainColor,
                    HoverMainColor = settings.HoverMainColor,
                    BorderColor = settings.BorderColor,
                    SiteName = settings.SiteName,
                    ShowLogin = settings.ShowLogin,
                    NavigationLogoUrl = settings.NavigationLogo?.Url(mode: UrlMode.Relative) ?? "#",
                    TextColorWhite = settings.TextColorWhite,
                    Navigation = settings.Navigation.ToItems<NavigationItem>().ToArray(),
                    FooterText = settings.FooterText,
                    FooterLinks = settings.FooterLinks?.ToArray() ?? [],
                    Keywords = settings.KeywordImages.ToItems<KeywordImage>().Select(it => new KeywordImageConfig(it.Keyword, it.Image?.Url(mode: UrlMode.Relative))
                    {
                        DiscordIcon = $"<:{it.DiscordIconName}:{it.DiscordIconID}>"
                    }).ToArray(),
                    AllowPricing = settings.AllowPricingSync,
                    RedditSettings = new RedditSettingsConfig
                    {
                        Enabled = settings.AllowRedditIntegration,
                        Username = settings.RedditUsername,
                        Password = settings.RedditPassword,
                        ClientId = settings.RedditClientID,
                        ClientSecret = settings.RedditClientSecret,
                        Subreddit = settings.RedditSubreddit
                    },
                    SortOptions = settings.SortOptions.ToItems<SortOption>().ToArray(),
                    CardOverviewIdentifier = settings.CardOverviewIdentifier,
                    ShowReprintFilter = settings.ShowReprintFilter,
                    BaseUrl = settings.BaseUrl,
                    AIPromptFolder = settings.PromptFolder,
                    DeckRenderConfig = deckRenderConfig,
                    ApiOnly = settings.ApiOnly,
                    CardMetaTitle = settings.CardMetaTitle,
                    CardMetaDescription = settings.CardMetaDescription
                };
            }, TimeSpan.FromMinutes(10))!;
        }

        public void ClearSiteSettingsCache()
        {
            _cache.ClearByKey(SiteSettingsCacheKeyPrefix);
        }

        public TournamentSettingsConfig? GetTournamentSettings()
        {
            using var ctx = _umbracoContextFactory.EnsureUmbracoContext();
            var settings = _siteService.GetRoot().FirstChild<Settings>()?.FirstChild<TournamentSettings>();
            if (settings is null) return null;

            return new TournamentSettingsConfig
            {
                Discovery = settings.Discovery?.ToArray() ?? []
            };
        }

        public DeckSettings GetDeckSettings()
        {
            using var ctx = _umbracoContextFactory.EnsureUmbracoContext();
            return _siteService.GetRoot().FirstChild<Settings>().FirstChild<DeckSettings>();
        }

        public DeckTypeModel[] GetTypes()
        {
            using var ctx = _umbracoContextFactory.EnsureUmbracoContext();
            return _siteService.GetSettings().Children<SquadSettings>()?.Select(it => new DeckTypeModel
            {
                Id = it.TypeID,
                DisplayName = it.TypeDisplayName!
            }).ToArray() ?? Array.Empty<DeckTypeModel>();
        }

        public SquadSettings GetSquadSettings()
        {
            using var ctx = _umbracoContextFactory.EnsureUmbracoContext();
            return _siteService.GetRoot().FirstChild<Settings>().FirstChild<SquadSettings>();
        }

        public SquadSettings GetSquadSettings(int typeId)
        {
            using var ctx = _umbracoContextFactory.EnsureUmbracoContext();
            return _siteService.GetRoot().FirstChild<Settings>().FirstChild<SquadSettings>(it => it.TypeID == typeId);
        }

        public SquadSettings[] GetConvertibleSquadSettings(SquadSettings squadSettings)
        {
            using var ctx = _umbracoContextFactory.EnsureUmbracoContext();
            return squadSettings.Value<IEnumerable<IPublishedContent>>("convertibleTo")?.OfType<SquadSettings>().ToArray() ?? [];
        }

        public IEnumerable<SquadSettings> GetAllSquadSettings()
        {
            using var ctx = _umbracoContextFactory.EnsureUmbracoContext();
            return _siteService.GetSettings().Children<SquadSettings>()?.ToArray() ?? Array.Empty<SquadSettings>();
        }

        public CardSettings GetCardSettings()
        {
            using var ctx = _umbracoContextFactory.EnsureUmbracoContext();
            return _siteService.GetRoot().FirstChild<Settings>().FirstChild<CardSettings>();
        }

        public OverviewFilter[] GetOverviewFilters()
        {
            using var ctx = _umbracoContextFactory.EnsureUmbracoContext();
            return [.. GetCardSettings().OverviewFilters.ToItems<OverviewFilter>()];
        }

        public SortingItem[] GetOverviewSortings()
        {
            using var ctx = _umbracoContextFactory.EnsureUmbracoContext();
            return [.. GetCardSettings().OverviewSortings.ToItems<SortingItem>()];
        }

        public CardSorting[] GetOverviewSorting(string sortBy)
        {
            var sorting = GetOverviewSortings().FirstOrDefault(it => it.Value == sortBy);
            return sorting is null ? [] : [.. sorting.ToCardSortings()];
        }

        public DiscordSettingsConfig? GetDiscordSettings()
        {
            using var ctx = _umbracoContextFactory.EnsureUmbracoContext();
            var settings = _siteService.GetRoot().FirstChild<Settings>()?.FirstChild<DiscordSettings>();
            if (settings is null) return null;
            return new DiscordSettingsConfig { Token = settings.Token!, BaseUrl = settings.BaseUrl!, FooterText = settings.EmbedFooterText };
        }

        public CollectionSettingsConfig GetCollectionSettings()
        {
            using var ctx = _umbracoContextFactory.EnsureUmbracoContext();
            var settings = _siteService.GetRoot().FirstChild<Settings>()?.FirstChild<CollectionSettings>();
            if (settings is null) return new CollectionSettingsConfig();
            return new CollectionSettingsConfig
            {
                AllowCardCollecting = settings.AllowCardCollecting,
                AllowSetCollecting = settings.AllowSetCollecting,
                MainIdentifier = settings.MainIdentifier?.Name!,
                ShowProgressBar = settings.ShowProgressBar,
                MissingCopiesThreshold = settings.MissingCopiesThreshold,
                ImportMappings = settings.Mapping.ToItems<ImportMapping>().ToArray()
            };
        }
    }
}
