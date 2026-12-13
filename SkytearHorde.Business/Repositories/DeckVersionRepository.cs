using SkytearHorde.Entities.Enums;
using SkytearHorde.Entities.Generated;
using SkytearHorde.Entities.Models.Business;
using SkytearHorde.Entities.Models.Database;
using Umbraco.Cms.Core.Cache;
using Umbraco.Cms.Infrastructure.Scoping;
using Umbraco.Extensions;

namespace SkytearHorde.Business.Repositories
{
    public class DeckVersionRepository
    {
        private readonly IScopeProvider _scopeProvider;
        //private readonly Cache.IRepositoryCachePolicy<Deck, int> _cachePolicy;

        public DeckVersionRepository(IScopeProvider scopeProvider, IAppPolicyCache cache)
        {
            _scopeProvider = scopeProvider;

            //var policyOptions = new Cache.RepositoryCachePolicyOptions();
            //_cachePolicy = new Cache.DefaultRepositoryCachePolicy<Deck, int>(cache, policyOptions);
        }

        /*public DeckVersion? GetLatest(int deckId, DeckStatus status)
        {
            using var scope = _scopeProvider.CreateScope();

            var isPublished = status == DeckStatus.Published;
            scope.Database.FirstOrDefault<DeckVersionDBModel>(scope.SqlContext.Sql()
                .SelectAll()
                .From<DeckVersionDBModel>()
                .Where<DeckVersionDBModel>(it => it.DeckId == deckId && it.Published == isPublished && it.IsCurrent));
        }*/

        public DeckHistoryVersion[] GetPublishedVersions(int deckId)
        {
            using var scope = _scopeProvider.CreateScope();

            var versions = scope.Database.Fetch<DeckVersionDBModel>(scope.SqlContext.Sql()
                .SelectAll()
                .From<DeckVersionDBModel>()
                .Where<DeckVersionDBModel>(it => it.DeckId == deckId && it.Published)
                .OrderBy<DeckVersionDBModel>(it => it.CreatedDate, it => it.Id));
            if (versions.Count == 0) return [];

            var versionIds = versions.Select(it => it.Id).ToArray();
            var cards = scope.Database.Fetch<DeckCardDBModel>(scope.SqlContext.Sql()
                .SelectAll()
                .From<DeckCardDBModel>()
                .WhereIn<DeckCardDBModel>(it => it.VersionId, versionIds));
            var children = scope.Database.Fetch<DeckCardChildDBModel>(scope.SqlContext.Sql()
                .SelectAll()
                .From<DeckCardChildDBModel>()
                .WhereIn<DeckCardChildDBModel>(it => it.VersionId, versionIds));

            var sideboardParentIds = cards
                .Where(it => it.GroupId >= DeckRepository.FirstSideboardGroupId)
                .Select(it => it.Id)
                .ToHashSet();
            var cardsByVersion = cards
                .Select(it => (it.VersionId, Card: new DeckHistoryCard(it.CardId, it.Amount, it.GroupId >= DeckRepository.FirstSideboardGroupId)))
                .Concat(children.Select(it => (it.VersionId, Card: new DeckHistoryCard(it.CardId, it.Amount, sideboardParentIds.Contains(it.ParentId)))))
                .ToLookup(it => it.VersionId, it => it.Card);

            return [.. versions.Select(it => new DeckHistoryVersion
            {
                Name = it.Name,
                Description = it.Description,
                CreatedDate = it.CreatedDate,
                Cards = [.. cardsByVersion[it.Id]]
            })];
        }

        private DeckVersion Map(DeckVersionDBModel dbModel)
        {
            return new DeckVersion
            {
                Id = dbModel.Id,
                Cards = dbModel.DeckCards.Select(it => new DeckCard(it.CardId, it.GroupId, it.SlotId, it.Amount)).ToList()
            };
        }
    }
}
