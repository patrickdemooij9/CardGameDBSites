using NPoco;
using SkytearHorde.Entities.Enums;
using SkytearHorde.Entities.Models.Business;
using SkytearHorde.Entities.Models.Business.Repository;
using SkytearHorde.Entities.Models.Database;
using System.Diagnostics;
using Umbraco.Cms.Core.Cache;
using Umbraco.Cms.Infrastructure.Persistence;
using Umbraco.Cms.Infrastructure.Scoping;
using Umbraco.Extensions;

namespace SkytearHorde.Business.Repositories
{
    public class DeckRepository
    {
        public const string CacheKey = "DeckRepository_";
        public const int FirstSideboardGroupId = 99;

        private readonly IScopeProvider _scopeProvider;
        private readonly Cache.DeckRepositoryCachePolicy _publishedCachePolicy;
        private readonly Cache.DeckRepositoryCachePolicy _unpublishedCachePolicy;

        public DeckRepository(IScopeProvider scopeProvider, IAppPolicyCache cache)
        {
            _scopeProvider = scopeProvider;

            var publishedPolicyOptions = new Cache.RepositoryCachePolicyOptions(() => PerformCount(DeckStatus.Published))
            {
                CacheBaseKey = $"uRepo_{typeof(Deck).Name}_Published_"
            };
            _publishedCachePolicy = new Cache.DeckRepositoryCachePolicy(cache, publishedPolicyOptions);

            var unpublishedPolicyOptions = new Cache.RepositoryCachePolicyOptions(() => PerformCount(DeckStatus.Saved))
            {
                CacheBaseKey = $"uRepo_{typeof(Deck).Name}_Unpublished_"
            };
            _unpublishedCachePolicy = new Cache.DeckRepositoryCachePolicy(cache, unpublishedPolicyOptions);
        }

        public int Create(Deck deck)
        {
            GetCachePolicy(deck.IsPublished).Create(deck, DoCreate);

            return deck.Id;
        }

        private void DoCreate(Deck deck)
        {
            using var scope = _scopeProvider.CreateScope();

            var deckModel = new DeckDBModel
            {
                CreatedBy = deck.CreatedBy,
                CreatedDate = DateTime.UtcNow,
                DeckType = deck.TypeId,
                SiteId = deck.SiteId,
                Score = deck.Score,
                IsLegal = deck.IsLegal,
                Source = (int)deck.Source
            };
            scope.Database.Insert(deckModel);

            var versionModel = new DeckVersionDBModel
            {
                DeckId = deckModel.Id,
                Name = deck.Name,
                Description = deck.Description,
                CreatedDate = deckModel.CreatedDate,
                Published = deck.IsPublished,
                IsCurrent = true
            };
            scope.Database.Insert(versionModel);

            var (cards, children) = MapToDBCards(deck.Cards, versionModel.Id);
            var (sideboardCards, sideboardChildren) = MapToDBCards(deck.Sideboard, versionModel.Id);

            scope.Database.InsertBulk(cards.Concat(sideboardCards));
            scope.Database.InsertBulk(children.Concat(sideboardChildren));

            scope.Complete();

            deck.Id = deckModel.Id;
        }

        public void Update(Deck deck)
        {
            GetCachePolicy(deck.IsPublished).Update(deck, DoUpdate);
        }

        private void DoUpdate(Deck deck)
        {
            using var scope = _scopeProvider.CreateScope();

            var deckDB = scope.Database.FirstOrDefault<DeckDBModel>(scope.SqlContext.Sql()
                .SelectAll()
                .From<DeckDBModel>()
                .Where<DeckDBModel>(it => it.Id == deck.Id));

            deckDB.Source = (int)deck.Source;
            deckDB.Score = deck.Score;

            // A private draft must not change the legality of the version the public sees.
            var hasPublishedVersion = scope.Database.FirstOrDefault<DeckVersionDBModel>(scope.SqlContext.Sql()
                .SelectAll()
                .From<DeckVersionDBModel>()
                .Where<DeckVersionDBModel>(it => it.DeckId == deck.Id && it.Published && it.IsCurrent)) != null;
            if (deck.IsPublished || !hasPublishedVersion || deckDB.DeckType != deck.TypeId)
            {
                deckDB.IsLegal = deck.IsLegal;
            }
            deckDB.DeckType = deck.TypeId;

            scope.Database.Update(deckDB);

            var latestVersion = scope.Database.FirstOrDefault<DeckVersionDBModel>(scope.SqlContext.Sql()
                .SelectAll()
                .From<DeckVersionDBModel>()
                .Where<DeckVersionDBModel>(it => it.DeckId == deck.Id && it.Published == deck.IsPublished && it.IsCurrent));

            if (latestVersion != null)
            {
                latestVersion.IsCurrent = false;
                scope.Database.Update(latestVersion);
            }

            var versionModel = new DeckVersionDBModel
            {
                DeckId = deck.Id,
                Name = deck.Name,
                Description = deck.Description,
                CreatedDate = DateTime.UtcNow,
                Published = deck.IsPublished,
                IsCurrent = true
            };
            scope.Database.Insert(versionModel);

            var (cards, children) = MapToDBCards(deck.Cards, versionModel.Id);
            var (sideboardCards, sideboardChildren) = MapToDBCards(deck.Sideboard, versionModel.Id);

            scope.Database.InsertBulk(cards.Concat(sideboardCards));
            scope.Database.InsertBulk(children.Concat(sideboardChildren));

            scope.Complete();
        }

        public void SetScore(int deckId, int score)
        {
            using var scope = _scopeProvider.CreateScope();

            var deckDB = scope.Database.FirstOrDefault<DeckDBModel>(scope.SqlContext.Sql()
                .SelectAll()
                .From<DeckDBModel>()
                .Where<DeckDBModel>(it => it.Id == deckId));

            deckDB.Score = score;

            scope.Database.Update(deckDB);
            scope.Complete();

            ClearCache(deckId);
        }

        public DeckLegalityVersion[] GetCurrentVersionsForLegality(int siteId, int deckType)
        {
            using var scope = _scopeProvider.CreateScope();

            const string currentVersions = """
                INNER JOIN DeckVersion dv ON dv.Id = c.VersionId AND dv.IsCurrent = 1
                INNER JOIN Deck d ON d.Id = dv.DeckId
                WHERE d.SiteId = @0 AND d.DeckType = @1 AND d.IsDeleted = 0
                """;

            var versions = scope.Database.Fetch<DeckLegalityVersion>("""
                SELECT d.Id AS DeckId, dv.Id AS VersionId, dv.Published, d.IsLegal
                FROM Deck d
                INNER JOIN DeckVersion dv ON dv.DeckId = d.Id AND dv.IsCurrent = 1
                WHERE d.SiteId = @0 AND d.DeckType = @1 AND d.IsDeleted = 0
                """, siteId, deckType);

            var cards = scope.Database.Fetch<DeckVersionCardRow>(
                $"SELECT c.VersionId, c.CardId FROM DeckCard c {currentVersions}" +
                $" UNION SELECT c.VersionId, c.CardId FROM DeckCardChild c {currentVersions}",
                siteId, deckType).ToLookup(it => it.VersionId, it => it.CardId);

            scope.Complete();

            foreach (var version in versions)
            {
                version.CardIds = [.. cards[version.VersionId]];
            }

            return [.. versions];
        }

        public void SetLegal(IEnumerable<int> deckIds, bool isLegal)
        {
            using var scope = _scopeProvider.CreateScope();

            foreach (var group in deckIds.InGroupsOf(2000))
            {
                scope.Database.Execute($"UPDATE Deck SET IsLegal = @0 WHERE Id IN ({string.Join(',', group)})", isLegal);
            }

            scope.Complete();
        }

        public void DeleteDeck(int deckId)
        {
            DoDelete(deckId);
            ClearCache(deckId);
        }

        private void DoDelete(int deckId)
        {
            using var scope = _scopeProvider.CreateScope();

            var deck = scope.Database.FirstOrDefault<DeckDBModel>(scope.SqlContext.Sql()
                .SelectAll()
                .From<DeckDBModel>()
                .Where<DeckDBModel>(it => it.Id == deckId));
            if (deck is null) return;

            deck.IsDeleted = true;
            deck.DeletedDate = DateTime.UtcNow;

            scope.Database.Update(deck);

            scope.Complete();
        }

        public IEnumerable<Deck> GetAll(int siteId, DeckPagedRequest request, out int size)
        {
            var stopwatch = new Stopwatch();
            stopwatch.Restart();
            request.SiteId = siteId;
            var result = GetPaged(request, out size);
            if (request.Status != DeckStatus.None)
            {
                var isPublished = request.Status == DeckStatus.Published;
                result = result.Where(it => it.IsPublished == isPublished);
            }
            else
            {
                result = result
                    .GroupBy(it => it.Id)
                    .Select(it => it.OrderByDescending(d => d.UpdatedDate).First());
            }

            if (request.Cards.Length > 0)
            {
                result = result.Where(it => it.Cards.Any(c => request.Cards.Contains(c.CardId)));
            }

            var items = result.ToArray();
            stopwatch.Stop();

            return items;
        }

        private IEnumerable<Deck> GetAll(DeckStatus status, params int[]? ids)
        {
            if (status == DeckStatus.None)
            {
                var decks = new List<Deck>();
                decks.AddRange(_publishedCachePolicy.GetAll(ids, (ids) => DoGetAll(DeckStatus.Published, ids)));
                decks.AddRange(_unpublishedCachePolicy.GetAll(ids, (ids) => DoGetAll(DeckStatus.Saved, ids)));
                return decks;
            }
            else if (status == DeckStatus.Published)
            {
                return _publishedCachePolicy.GetAll(ids, (ids) => DoGetAll(DeckStatus.Published, ids));
            }
            return _unpublishedCachePolicy.GetAll(ids, (ids) => DoGetAll(DeckStatus.Saved, ids));
        }

        private IEnumerable<Deck> GetPaged(DeckPagedRequest request, out int size)
        {
            if (request.Status == DeckStatus.None)
            {
                var decks = new List<Deck>();
                decks.AddRange(_publishedCachePolicy.GetPaged(request, (request) => DoGetPaged(request, DeckStatus.Published), (ids) => DoGetAll(DeckStatus.Published, ids), out var publishedTotal));
                decks.AddRange(_unpublishedCachePolicy.GetPaged(request, (request) => DoGetPaged(request, DeckStatus.Saved), (ids) => DoGetAll(DeckStatus.Saved, ids), out var unpublishedTotal));
                size = publishedTotal + unpublishedTotal;
                return decks;
            }
            else if (request.Status == DeckStatus.Published)
            {
                return _publishedCachePolicy.GetPaged(request, (request) => DoGetPaged(request, DeckStatus.Published), (ids) => DoGetAll(DeckStatus.Published, ids), out size);
            }
            return _unpublishedCachePolicy.GetPaged(request, (request) => DoGetPaged(request, DeckStatus.Saved), (ids) => DoGetAll(DeckStatus.Saved, ids), out size);
        }

        private DeckPagedResult DoGetPaged(DeckPagedRequest request, DeckStatus status)
        {
            using var scope = _scopeProvider.CreateScope();

            var isPublished = status == DeckStatus.Published;
            var sql = BaseQuery(scope.SqlContext, isPublished);

            if (request.Cards.Length > 0)
            {
                sql = sql.InnerJoin(scope.SqlContext.Sql()
                        .Select<DeckCardDBModel>(it => it.VersionId)
                        .From<DeckCardDBModel>()
                        .Append($"WHERE [DeckCard].[CardId] in ({string.Join(',', request.Cards)})")
                        .GroupBy<DeckCardDBModel>(it => it.VersionId)
                        .Append($"HAVING COUNT(*) = {request.Cards.Length}"), "dc").On<DeckVersionDBModel, DeckCardDBModel>((left, right) => left.Id == right.VersionId, "dv", "dc");
            }

            if (request.UseUserCollectionId.HasValue)
            {
                var collectionSql = scope.SqlContext.Sql().Select("CardId, SUM(Amount) as 'Total'")
                    .From<CollectionCardDBModel>()
                    .Where<CollectionCardDBModel>(it => it.UserId == request.UseUserCollectionId.Value)
                    .GroupBy<CollectionCardDBModel>(it => it.CardId);
                var deckCardAmounts = scope.SqlContext.Sql("select dcc.VersionId, SUM(dcc.MissingCards) as 'MissingCards' " +
                    "from (" +
                    "select dcc.VersionId, dcc.CardId, (SELECT CASE WHEN (dcc.Amount - ISNULL(Total, 0)) < 0 THEN 0 ELSE (dcc.Amount - ISNULL(Total, 0)) END) as 'MissingCards' " +
                    "from DeckCard dcc " +
                    $"LEFT JOIN ({collectionSql.SQL}) c on dcc.CardId = c.CardId" +
                    ") dcc " +
                    "group by dcc.VersionId", request.UseUserCollectionId.Value);

                sql = sql.Append($"INNER JOIN ({deckCardAmounts.SQL}) cc ON cc.VersionId = dv.Id", request.UseUserCollectionId.Value);
            }

            sql = sql.Where<DeckDBModel>(it => !it.IsDeleted, "d")
                .Where<DeckDBModel>(it => it.SiteId == request.SiteId, "d")
                .Where<DeckVersionDBModel>(it => it.Published == isPublished, "dv");

            if (request.TypeId.HasValue)
            {
                sql = sql.Where<DeckDBModel>(it => it.DeckType == request.TypeId, "d");
            }

            if (request.UserId.HasValue)
            {
                sql = sql.Where<DeckDBModel>(it => it.CreatedBy == request.UserId, "d");
            }

            if (request.FolderId.HasValue)
            {
                sql = sql.Where<DeckDBModel>(it => it.FolderId == request.FolderId, "d");
            }
            else if (request.Unfiled)
            {
                sql = sql.Where<DeckDBModel>(it => it.FolderId == null, "d");
            }

            if (request.Source.HasValue)
            {
                sql = sql.Where<DeckDBModel>(it => it.Source == (int)request.Source, "d");
            }

            if (request.IsLegal.HasValue)
            {
                sql = sql.Where<DeckDBModel>(it => it.IsLegal == request.IsLegal.Value, "d");
            }

            if (request.DateFrom.HasValue)
            {
                sql = sql.Where<DeckDBModel>(it => it.CreatedDate >= request.DateFrom.Value, "d");
            }

            if (request.DateTo.HasValue)
            {
                // Use the start of the day after DateTo to include the entire DateTo day
                var dateTo = request.DateTo.Value.Date.AddDays(1);
                sql = sql.Where<DeckDBModel>(it => it.CreatedDate < dateTo, "d");
            }

            sql = request.OrderBy switch
            {
                "popular" => sql.OrderByDescending("Score"),
                "collection" => sql.OrderBy("MissingCards"),
                _ => sql.OrderByDescending("d.CreatedDate"),
            };

            var result = scope.Database.Page<DeckFetchModel>(request.Page, request.Take, sql);

            var deckCards = new List<DeckCardDBModel>();
            var deckCardChildren = new List<DeckCardChildDBModel>();

            foreach (var deckGroup in result.Items.InGroupsOf(2000))
            {
                var group = deckGroup.ToArray();

                deckCards.AddRange(scope.Database.Fetch<DeckCardDBModel>(scope.SqlContext.Sql().SelectAll()
                    .From<DeckCardDBModel>()
                    .WhereIn<DeckCardDBModel>(it => it.VersionId, group.Select(it => it.LatestVersionId))));

                deckCardChildren.AddRange(scope.Database.Fetch<DeckCardChildDBModel>(scope.SqlContext.Sql().SelectAll()
                    .From<DeckCardChildDBModel>()
                    .WhereIn<DeckCardChildDBModel>(it => it.VersionId, group.Select(it => it.LatestVersionId))));
            }

            var groupedDeckCards = deckCards.GroupBy(it => it.VersionId).ToDictionary(it => it.Key, it => it);
            var groupedDeckCardChildren = deckCardChildren.GroupBy(it => it.VersionId).ToDictionary(it => it.Key, it => it);

            var decks = new List<Deck>();
            foreach (var deck in result.Items)
            {
                decks.Add(ToModel(deck, groupedDeckCards.GetValue(deck.LatestVersionId)?.ToArray() ?? [], groupedDeckCardChildren.GetValue(deck.LatestVersionId)?.ToArray() ?? []));
            }
            return new DeckPagedResult
            {
                Decks = [.. decks],
                Total = (int)result.TotalItems
            };
        }

        private IEnumerable<Deck> DoGetAll(DeckStatus status, params int[]? ids)
        {
            using var scope = _scopeProvider.CreateScope();

            var isPublished = status == DeckStatus.Published;
            var sql = BaseQuery(scope.SqlContext, isPublished)
                .Where<DeckVersionDBModel>(it => it.Published == isPublished, "dv")
                .Where<DeckDBModel>(it => !it.IsDeleted, "d");

            if (ids?.Length > 0)
            {
                // A List, not an array: C# 14 binds array.Contains to a span overload that NPoco cannot translate.
                var idList = ids.ToList();
                sql = sql.Where<DeckDBModel>(it => idList.Contains(it.Id), "d");
            }

            var deckCards = new List<DeckCardDBModel>();
            var deckCardChildren = new List<DeckCardChildDBModel>();

            var decksDb = scope.Database.Fetch<DeckFetchModel>(sql.OrderByDescending("d.CreatedDate"));

            if (ids?.Length > 0)
            {
                foreach (var deckGroup in decksDb.InGroupsOf(2000))
                {
                    var group = deckGroup.Select(it => it.LatestVersionId).ToArray();
                    deckCards.AddRange(scope.Database.Fetch<DeckCardDBModel>(scope.SqlContext.Sql().SelectAll()
                        .From<DeckCardDBModel>()
                        .WhereIn<DeckCardDBModel>(it => it.VersionId, group)));

                    deckCardChildren.AddRange(scope.Database.Fetch<DeckCardChildDBModel>(scope.SqlContext.Sql().SelectAll()
                        .From<DeckCardChildDBModel>()
                        .WhereIn<DeckCardChildDBModel>(it => it.VersionId, group)));
                }
            }
            else //Get All
            {
                deckCards.AddRange(scope.Database.Fetch<DeckCardDBModel>(scope.SqlContext.Sql()
                    .Select<DeckCardDBModel>()
                    .From<DeckCardDBModel>()
                    .LeftJoin<DeckVersionDBModel>().On<DeckCardDBModel, DeckVersionDBModel>((left, right) => left.VersionId == right.Id)
                    .Where<DeckVersionDBModel>(it => it.IsCurrent)));

                deckCardChildren.AddRange(scope.Database.Fetch<DeckCardChildDBModel>(scope.SqlContext.Sql()
                    .Select<DeckCardChildDBModel>()
                    .From<DeckCardChildDBModel>()
                    .LeftJoin<DeckVersionDBModel>().On<DeckCardChildDBModel, DeckVersionDBModel>((left, right) => left.VersionId == right.Id)
                    .Where<DeckVersionDBModel>(it => it.IsCurrent)));
            }

            var groupedDeckCards = deckCards.GroupBy(it => it.VersionId).ToDictionary(it => it.Key, it => it);
            var groupedDeckCardChildren = deckCardChildren.GroupBy(it => it.VersionId).ToDictionary(it => it.Key, it => it);

            var decks = new List<Deck>();
            foreach (var deck in decksDb)
            {
                decks.Add(ToModel(deck, groupedDeckCards.GetValue(deck.LatestVersionId)?.ToArray() ?? [], groupedDeckCardChildren.GetValue(deck.LatestVersionId)?.ToArray() ?? []));
            }
            return decks.ToArray();
        }

        private int PerformCount(DeckStatus deckStatus)
        {
            using var scope = _scopeProvider.CreateScope();

            var isPublished = deckStatus == DeckStatus.Published;
            return scope.Database.First<int>(scope.SqlContext.Sql()
                .SelectCount()
                .From<DeckDBModel>()
                .LeftJoin<DeckVersionDBModel>().On<DeckDBModel, DeckVersionDBModel>((left, right) => left.Id == right.DeckId && right.IsCurrent)
                .Where<DeckDBModel>(it => !it.IsDeleted)
                .Where<DeckVersionDBModel>(it => it.Published == isPublished));
        }

        private Cache.IRepositoryCachePolicy<Deck, int> GetCachePolicy(bool isPublished)
        {
            return isPublished ? _publishedCachePolicy : _unpublishedCachePolicy;
        }

        public IEnumerable<Deck> Get(DeckStatus status = DeckStatus.Published, params int[] ids)
        {
            var result = GetAll(status, ids);
            if (status != DeckStatus.None)
            {
                var isPublished = status == DeckStatus.Published;
                result = result.Where(it => it.IsPublished == isPublished);
            }
            return result.ToArray();
        }

        public IEnumerable<Deck> GetHottest(int siteId, int typeId, int amount)
        {
            using var scope = _scopeProvider.CreateScope();

            var deckIds = scope.Database.Fetch<int>("select top(@0) d.Id, MAX(d.Score) as 'Score'" +
                " from Deck d" +
                " join DeckVersion dve on d.Id = dve.DeckId and dve.IsCurrent = 1 and dve.Published = 1" +
                " where d.SiteId = @1" +
                " and d.DeckType = @2" +
                " and d.IsDeleted = 0" +
                " group by d.Id" +
                " order by 'Score' desc;", amount, siteId, typeId);

            return Get(DeckStatus.Published, deckIds.ToArray());
        }

        public Dictionary<int, bool> Exists(IEnumerable<int> ids)
        {
            var requestedIds = ids.ToArray();
            using var scope = _scopeProvider.CreateScope();

            var existingIds = scope.Database.Fetch<int>(scope.SqlContext.Sql()
                .Select<DeckDBModel>(it => it.Id)
                .From<DeckDBModel>()
                .WhereIn<DeckDBModel>(it => it.Id, requestedIds));

            return requestedIds.ToDictionary(it => it, existingIds.Contains);
        }

        /// <summary>
        /// Assigns the given decks to a folder (or unfiles them when <paramref name="folderId"/> is null).
        /// Ownership and site are enforced in the update so a caller can only move their own decks.
        /// This only touches the stable Deck row (no new version is created).
        /// </summary>
        public void SetFolder(IEnumerable<int> deckIds, int? folderId, int userId, int siteId)
        {
            // A List, not an array: C# 14 binds array.Contains to a span overload that NPoco cannot translate.
            var ids = deckIds.Distinct().ToList();
            if (ids.Count == 0) return;

            using (var scope = _scopeProvider.CreateScope())
            {
                var sql = scope.SqlContext.Sql()
                    .Append("UPDATE Deck SET FolderId = @0", folderId)
                    .Where<DeckDBModel>(it => ids.Contains(it.Id) && it.CreatedBy == userId && it.SiteId == siteId);
                scope.Database.Execute(sql);
                scope.Complete();
            }

            foreach (var id in ids)
            {
                ClearCache(id);
            }
            ClearPagedCache();
        }

        /// <summary>
        /// Returns the number of (non-deleted) decks the user has in each of their folders, keyed by FolderId.
        /// </summary>
        public Dictionary<int, int> GetFolderDeckCounts(int userId, int siteId)
        {
            using var scope = _scopeProvider.CreateScope();

            var rows = scope.Database.Fetch<FolderDeckCountRow>(
                "SELECT FolderId, COUNT(*) as 'Count' FROM Deck" +
                " WHERE CreatedBy = @0 AND SiteId = @1 AND IsDeleted = 0 AND FolderId IS NOT NULL" +
                " GROUP BY FolderId", userId, siteId);

            return rows.ToDictionary(it => it.FolderId, it => it.Count);
        }

        private class FolderDeckCountRow
        {
            public int FolderId { get; set; }
            public int Count { get; set; }
        }

        public IEnumerable<int> GetDeckIdsByFolder(int folderId, int userId, int siteId)
        {
            using var scope = _scopeProvider.CreateScope();

            return scope.Database.Fetch<int>(scope.SqlContext.Sql()
                .Select<DeckDBModel>(it => it.Id)
                .From<DeckDBModel>()
                .Where<DeckDBModel>(it => it.FolderId == folderId && it.CreatedBy == userId && it.SiteId == siteId));
        }

        public void ClearCache(int id)
        {
            _publishedCachePolicy.ClearCache(id);
            _unpublishedCachePolicy.ClearCache(id);
        }

        public void ClearAllCache()
        {
            _publishedCachePolicy.ClearAll();
            _unpublishedCachePolicy.ClearAll();
        }

        public void ClearPagedCache()
        {
            _publishedCachePolicy.ClearPaged();
            _unpublishedCachePolicy.ClearPaged();
        }

        public void ClearEntityCache(int id)
        {
            _publishedCachePolicy.ClearEntityOnly(id);
            _unpublishedCachePolicy.ClearEntityOnly(id);
        }

        private Deck ToModel(DeckFetchModel deck, DeckCardDBModel[] cards, DeckCardChildDBModel[] cardChildren)
        {
            var normalCards = cards.Where(it => it.GroupId < FirstSideboardGroupId).ToArray();
            var sideboardCards = cards.Where(it => it.GroupId >= FirstSideboardGroupId).ToArray();
            return new Deck(deck.Id, deck.Name)
            {
                Description = deck.Description,
                CreatedDate = deck.CreatedDate,
                UpdatedDate = deck.UpdatedDate,
                CreatedBy = deck.CreatedBy,
                Source = (DeckSource)deck.Source,
                SiteId = deck.SiteId,
                TypeId = deck.DeckType,
                AmountOfLikes = deck.AmountOfLikes,
                IsPublished = deck.Published,
                IsLegal = deck.IsLegal,
                Score = deck.Score,
                TotalViews = deck.TotalViews,
                FolderId = deck.FolderId,
                Cards = [.. normalCards.Select(it => new DeckCard(it.CardId, it.GroupId, it.SlotId, it.Amount)
                {
                    Children = [.. cardChildren.Where(c => c.ParentId == it.Id).Select(c => new DeckCardChild
                    {
                        Id = c.Id,
                        CardId = c.CardId,
                        Amount = c.Amount
                    })]
                })],
                Sideboard = [.. sideboardCards.Select(it => new DeckCard(it.CardId, it.GroupId, it.SlotId, it.Amount)
                {
                    Children = [.. cardChildren.Where(c => c.ParentId == it.Id).Select(c => new DeckCardChild
                    {
                        Id = c.Id,
                        CardId = c.CardId,
                        Amount = c.Amount
                    })]
                })]
            };
        }

        private Sql<ISqlContext> BaseQuery(ISqlContext sqlContext, bool isPublished)
        {
            return sqlContext.Sql()
                .Select("d.Id, dv.Id as LatestVersionId, dv.Name, dv.Description, d.CreatedDate, dv.CreatedDate as UpdatedDate, d.CreatedBy, dv.Published, d.SiteId, d.DeckType, d.Source, d.IsDeleted, d.IsLegal, d.Score, d.TotalViews, d.TotalLikes as 'AmountOfLikes', d.FolderId")
                .From<DeckDBModel>("d")
                .LeftJoin<DeckVersionDBModel>("dv").On<DeckDBModel, DeckVersionDBModel>((left, right) => left.Id == right.DeckId && right.IsCurrent, "d", "dv");
        }

        private (DeckCardDBModel[] cards, DeckCardChildDBModel[] children) MapToDBCards(List<DeckCard> deckCards, int versionId)
        {
            var cards = new List<DeckCardDBModel>();
            var children = new List<DeckCardChildDBModel>();
            foreach (var card in deckCards)
            {
                var deckCardDB = new DeckCardDBModel
                {
                    VersionId = versionId,
                    CardId = card.CardId,
                    Amount = card.Amount,
                    GroupId = card.GroupId,
                    SlotId = card.SlotId
                };
                cards.Add(deckCardDB);

                foreach (var child in card.Children)
                {
                    children.Add(new DeckCardChildDBModel
                    {
                        VersionId = versionId,
                        CardId = child.CardId,
                        Amount = child.Amount,
                        ParentId = deckCardDB.Id
                    });
                }
            }
            return (cards.ToArray(), children.ToArray());
        }
    }
}