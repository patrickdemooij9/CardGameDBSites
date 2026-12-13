using AdServer.Middleware;
using AdServer.Repositories.AdRepository;
using AdServer.Repositories.CampaignRepository;
using AdServer.Repositories.MetricDataRepository;
using AdServer.Repositories.MetricRepository;
using Lucene.Net.Search;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using SkytearHorde.Business.BackgroundRunners;
using SkytearHorde.Business.Config;
using SkytearHorde.Business.ContentFinders;
using SkytearHorde.Business.CustomCardMaker;
using SkytearHorde.Business.DataSources.Overview;
using SkytearHorde.Business.Discord;
using SkytearHorde.Business.Facts;
using SkytearHorde.Business.Facts.Generators;
using SkytearHorde.Business.Helpers;
using SkytearHorde.Business.Keywords;
using SkytearHorde.Business.Middleware;
using SkytearHorde.Business.Processors;
using SkytearHorde.Business.Repositories;
using SkytearHorde.Business.Repositories.AdServer;
using SkytearHorde.Business.Services;
using SkytearHorde.Business.Services.Search;
using SkytearHorde.Business.Services.Site;
using SkytearHorde.Business.Startup.Migrations;
using SkytearHorde.Business.Tournaments;
using SkytearHorde.Entities.Interfaces;
using Umbraco.Cms.Core.Composing;
using Umbraco.Cms.Core.DeliveryApi;
using Umbraco.Cms.Core.DependencyInjection;
using Umbraco.Cms.Web.Common.ApplicationBuilder;

namespace SkytearHorde.Business.Startup
{
    public class MainComposer : IComposer
    {
        public void Compose(IUmbracoBuilder builder)
        {
            builder.Services.Configure<UmbracoPipelineOptions>(options =>
            {
                options.AddFilter(new UmbracoPipelineFilter("CorsPolicy",
                    postPipeline: applicationBuilder =>
                    {
                        applicationBuilder.UseCors("api");
                    }
                    ));
            });

            builder.Services.AddSingleton<BlockListJsonService>();
            builder.Services.AddSingleton<CardService>();
            builder.Services.AddSingleton<CardPageService>();
            builder.Services.AddSingleton<CardFilterLandingService>();
            builder.Services.AddSingleton<MetaCardPageService>();
            builder.Services.AddSingleton<SettingsService>();
            builder.Services.AddSingleton<DeckService>();
            builder.Services.AddSingleton<DeckLegalityService>();
            builder.Services.AddSingleton<ICardSearchService, CardSearchService>();
            builder.Services.AddSingleton<DeckListService>();
            builder.Services.AddSingleton<DeckFolderService>();
            builder.Services.AddSingleton<MemberSettingsService>();
            builder.Services.AddSingleton<ContentCreatorService>();
            builder.Services.AddSingleton<DeckTrackingProcessor>();
            builder.Services.AddSingleton<SkillSetService>();
            builder.Services.AddSingleton<IAbilityFormatter, AbilityFormatter>();
            builder.Services.AddScoped<MemberInfoService>();
            builder.Services.AddSingleton<CommentService>();
            builder.Services.AddScoped<CollectionService>();
            builder.Services.AddSingleton<CardPriceService>();
            builder.Services.AddSingleton<CardPriceSyncService>();
            builder.Services.AddSingleton<TcgPlayerIdService>();
            builder.Services.AddScoped<RandomizeService>();
            builder.Services.AddScoped<TournamentService>();
            builder.Services.AddSingleton<MetaSnapshotService>();
            builder.Services.AddSingleton<MetaTierService>();
            builder.Services.AddScoped<FactService>();
            builder.Services.AddSingleton<CardSearchFieldsFinder>();
            builder.Services.AddSingleton<CardImportQueueService>();

            builder.Services.AddSingleton<DeckRepository>();
            builder.Services.AddSingleton<DeckVersionRepository>();
            builder.Services.AddSingleton<DeckViewRepository>();
            builder.Services.AddSingleton<DeckListRepository>();
            builder.Services.AddSingleton<DeckFolderRepository>();
            builder.Services.AddSingleton<MemberSettingsRepository>();
            builder.Services.AddSingleton<ContentCreatorBlogPostRepository>();
            builder.Services.AddSingleton<DeckLikeRepository>();
            builder.Services.AddSingleton<DeckCalculateScoreRepository>();
            builder.Services.AddSingleton<DeckCommentRepository>();
            builder.Services.AddSingleton<CardCommentRepository>();
            builder.Services.AddSingleton<CollectionSetRepository>();
            builder.Services.AddSingleton<CollectionCardRepository>();
            builder.Services.AddSingleton<CardPriceRepository>();
            builder.Services.AddSingleton<SetPriceRepository>();
            builder.Services.AddSingleton<CardRepository>();
            builder.Services.AddSingleton<CollectionPackRepository>();
            builder.Services.AddSingleton<RedditDailyCardRepository>();
            builder.Services.AddSingleton<RedditBotCommentRepository>();
            builder.Services.AddSingleton<DailyCardChallengeRepository>();
            builder.Services.AddSingleton<DailyCardGameSessionRepository>();
            builder.Services.AddSingleton<DailyCardGameGuessRepository>();
            builder.Services.AddSingleton<TournamentRepository>();
            builder.Services.AddSingleton<TournamentImportQueueRepository>();
            builder.Services.AddSingleton<PeriodRepository>();
            builder.Services.AddSingleton<MetaSnapshotRepository>();
            builder.Services.AddSingleton<CardImportQueueRepository>();

            builder.Services.AddSingleton<IAdRepository, AdRepository>();
            builder.Services.AddSingleton<IMetricRawDataRepository, MetricRawDataRepository>();
            builder.Services.AddSingleton<IMetricRepository, MetricRepository>();
            builder.Services.AddSingleton<ICampaignRepository, CampaignRepository>();

            builder.Services.AddScoped<CardMaker>();
            builder.Services.AddScoped<CardImporterService>();
            builder.Services.AddScoped<CardAttributeUpdateService>();
            builder.Services.AddScoped<CardKeywordService>();

            builder.Services.AddSingleton<ISiteAccessor, SiteAccessor>();
            builder.Services.AddSingleton<ISiteService, SiteService>();

            builder.Services.AddSingleton<ViewSessionGenerator>();
            builder.Services.AddSingleton<ViewTrackingProcessor>();
            builder.Services.AddScoped<DailyGameService>();

            builder.Services.AddScoped<ViewRenderHelper>();

            builder.Services
                .AddScoped<IOverviewDataSource, CardOverviewDataSource>()
                .AddScoped<IOverviewDataSource, CollectionSetDetailDataSource>()
                .AddScoped<IOverviewDataSource, DeckOverviewDataSource>();

            builder.Services
                .AddScoped<ITournamentConnector, MeleeGGTournamentConnector>()
                .AddScoped<ITournamentDiscoverer, MeleeGGTournamentConnector>();

            builder.Services
                .AddScoped<IFactGenerator, HighestHealthUnitGenerator>()
                .AddScoped<IFactGenerator, HighestPowerUnitGenerator>()
                .AddScoped<IFactGenerator, MostTraitsGenerator>()
                .AddScoped<IFactGenerator, NewestTraitsGenerator>()
                .AddScoped<IFactGenerator, FirstToReachHealthGenerator>()
                .AddScoped<IFactGenerator, MostCommonTraitGenerator>()
                .AddScoped<IFactGenerator, MostExpensiveCardGenerator>()
                .AddScoped<IFactGenerator, LeastExpensiveCardGenerator>()
                .AddScoped<IFactGenerator, LongestAbilityGenerator>();

            builder.ContentFinders().Append<CardPageContentFinder>();
            builder.ContentFinders().Append<DeckContentFinder>();
            builder.ContentFinders().Append<ListContentFinder>();
            builder.ContentFinders().Append<SetContentFinder>();

            builder.Services.AddSingleton<IApiContentPathResolver, CustomApiContentPathResolver>();

            builder.Components().Append<MigrationComponent>();
            builder.Components().Append<DiscordBotComponent>();
            builder.Components().Append<ExamineSiteIdComponent>();
            builder.Components().Append<ExamineCardValuesComponent>();
            //builder.Components().Append<ViewSessionComponent>();

            builder.Services.AddHostedService<DeckTrackingSyncTask>();
            //builder.Services.AddHostedService<PageViewSyncTask>();
            builder.Services.AddHostedService<CreatorSyncTask>();
            builder.Services.AddHostedService<DeckCalculatorTask>();
            //builder.Services.AddHostedService<AdReportTask>();
            builder.Services.AddHostedService<CardPriceSyncTask>();
            builder.Services.AddHostedService<RedditDailyCardTask>();
            builder.Services.AddHostedService<RedditBotTask>();
            builder.Services.AddHostedService<DeckViewCleanupTask>();
            builder.Services.AddHostedService<CardImportQueueCleanupTask>();
            builder.Services.AddHostedService<TournamentImportQueueTask>();
            builder.Services.AddHostedService<TournamentDiscoveryTask>();

            builder.Services.ConfigureOptions<ConfigureExternalIndexOptions>();

            BooleanQuery.MaxClauseCount = Int32.MaxValue;

            builder.Services.Configure<UmbracoPipelineOptions>(options =>
            {
                options.AddFilter(new UmbracoPipelineFilter(
                    "DeckTracker",
                    applicationBuilder =>
                    {
                        applicationBuilder.UseMiddleware<SiteSetterMiddleware>();
                        //applicationBuilder.UseMiddleware<AdRedirectMiddleware>();
                        applicationBuilder.UseMiddleware<TrackDeckMiddleware>();
                        //applicationBuilder.UseMiddleware<TrackViewMiddleware>();
                        applicationBuilder.UseMiddleware<FaviconMiddleware>();
                    },
                    applicationBuilder =>
                    {
                    },
                    applicationBuilder => { }
                ));
            });
        }
    }
}
