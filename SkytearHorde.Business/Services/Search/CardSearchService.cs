using Examine;
using Examine.Search;
using Microsoft.Extensions.DependencyInjection;
using SkytearHorde.Business.Extensions;
using SkytearHorde.Business.Services;
using SkytearHorde.Entities.Models.Business;
using Umbraco.Extensions;

namespace SkytearHorde.Business.Services.Search
{
    public class CardSearchService : ICardSearchService
    {
        private readonly IExamineManager _examineManager;
        private readonly CardSearchFieldsFinder _cardSearchFieldsFinder;
        private readonly IServiceProvider _serviceProvider;

        public CardSearchService(
            IExamineManager examineManager,
            CardSearchFieldsFinder cardSearchFieldsFinder,
            IServiceProvider serviceProvider)
        {
            _examineManager = examineManager;
            _cardSearchFieldsFinder = cardSearchFieldsFinder;
            _serviceProvider = serviceProvider;
        }

        public int[] GetCollectionCardIds(int memberId)
        {
            using var scope = _serviceProvider.CreateScope();
            var _collectionService = scope.ServiceProvider.GetService<CollectionService>()!;
            var collectionCards = _collectionService.GetCardsByUser(memberId);
            return collectionCards.Select(it => it.CardId).Distinct().ToArray();
        }

        public int[] Search(CardSearchQuery query, out int totalItems)
        {
            Dictionary<int, CollectionCardItem[]> collectionCards = [];
            if (query.MemberId.HasValue && (query.CollectionMode != CardSearchCollectionMode.Ignore || query.OrderBy.FirstOrDefault()?.Field == "collection"))
            {
                using var scope = _serviceProvider.CreateScope();
                var _collectionService = scope.ServiceProvider.GetService<CollectionService>()!;

                collectionCards = _collectionService.GetCardsByUser(query.MemberId.Value)
                    .GroupBy(it => it.CardId)
                    .Where(it =>
                        query.CollectionMode == CardSearchCollectionMode.Ignore ||
                        query.CollectionMode == CardSearchCollectionMode.InCollection ||
                        query.CollectionMode == CardSearchCollectionMode.NoCopies ||
                        (query.CollectionMode == CardSearchCollectionMode.MissingCopies && it.Sum(c => c.Amount) < query.MissingCopiesThreshold))
                    .ToDictionary(it => it.Key, it => it.ToArray());
            }

            if (query.CollectionMode != CardSearchCollectionMode.Ignore && query.MemberId.HasValue)
            {
                var collectionCardIds = collectionCards.Keys.ToArray();
                if (collectionCardIds.Length > 0)
                {
                    query.FilterClauses.Add(new CardSearchFilterClause
                    {
                        ClauseType = query.CollectionMode == CardSearchCollectionMode.NoCopies ? CardSearchFilterClauseType.NOT : CardSearchFilterClauseType.AND,
                        Filters = [new CardSearchFilter
                        {
                            Alias = "baseId",
                            Values = [.. collectionCardIds.Select(id => id.ToString())],
                            Mode = CardSearchFilterMode.Contains
                        }]
                    });
                }
                else if (query.CollectionMode == CardSearchCollectionMode.InCollection || query.CollectionMode == CardSearchCollectionMode.MissingCopies)
                {
                    totalItems = 0;
                    return [];
                }
            }

            if (!_examineManager.TryGetIndex("CardIndex", out var index))
            {
                totalItems = 0;
                return Array.Empty<int>();
            }

            var searcher = index.Searcher
                .CreateQuery()
                .NativeQuery($"+__IndexType:content");

            foreach (var filterClause in query.FilterClauses)
            {
                var filters = filterClause.Filters.Where(it => it.Values.Length > 0).ToArray();
                if (filters.Length == 0)
                {
                    continue;
                }

                GetQuery(searcher, filterClause.ClauseType).Group(GetFiltersOperation(filters, index.FieldDefinitions));

                /*foreach (var filter in filters)
                {
                    var actualValue = filter.Values.Select(it => it.Replace(" ", "")).ToArray();
                    switch (filter.Mode)
                    {
                        case CardSearchFilterMode.Include:
                            searcher.And().GroupedOr([$"CustomField.{filter.Alias}"], actualValue);
                            break;
                        case CardSearchFilterMode.Exclude:
                            searcher.And().GroupedNot([$"CustomField.{filter.Alias}"], actualValue);
                            break;
                    }
                }*/

                //searcher.Not().NativeQuery("(CustomField.Type:seeker OR CustomField.Type:agent)");
                //searcher.And().Group(GetFiltersOperation(filters));
                //searcher.And().GroupedOr([$"CustomField.{filter.Alias}"], actualValue)
                //searcher.And(GetFiltersOperation(filters));
            }

            searcher.And().Field("siteId", query.SiteId.ToString());
            if (query.SetId.HasValue)
            {
                searcher.And().Field("CustomField.SetId", query.SetId.Value.ToString());
            }
            if (query.VariantTypeIds.Length > 0)
            {
                searcher.And().GroupedOr(["VariantType"], query.VariantTypeIds.Select(id => id.ToString()).ToArray());
            }
            if (!query.IncludeHideFromDeck || query.LegalForDeckTypeId.HasValue)
            {
                searcher.And().Field("DecksOnly", 1.ToString());
            }
            if (!query.IncludeReprintedCards)
            {
                searcher.And().Field("IsReprint", 0.ToString());
            }
            if (query.LegalForDeckTypeId.HasValue)
            {
                searcher.Not().Field("NonLegalDeckTypes", query.LegalForDeckTypeId.Value.ToString());
            }

            if (!string.IsNullOrWhiteSpace(query.Query))
            {
                var splitQuery = query.Query.ToSearchFriendly().Split(' ');
                var searchFields = new List<string> { "name" };
                searchFields.AddRange(_cardSearchFieldsFinder.GetGeneralFieldsToSearch());
                // The analyzer drops symbol-only tokens at index time, so requiring them would match nothing.
                foreach (var queryItem in splitQuery.Where(it => it.Any(char.IsLetterOrDigit)))
                {
                    searcher.And().GroupedOr(searchFields, queryItem.MultipleCharacterWildcard());
                }
            }
            else
            {
                if (query.OrderBy.Count == 0)
                {
                    searcher.OrderBy(new SortableField("sortOrder", SortType.Int));
                }
                else
                {
                    foreach (var orderBy in query.OrderBy)
                    {
                        var isDoubleField = orderBy.Field == "CustomField.Usage"; //TODO: FIX!
                        if (orderBy.IsDescending)
                        {
                            searcher.OrderByDescending(new SortableField(orderBy.Field, isDoubleField ? SortType.Double : SortType.Int));
                        }
                        else
                        {
                            searcher.OrderBy(new SortableField(orderBy.Field, SortType.String));
                        }
                    }
                }
            }

            if (collectionCards.Count > 0)
            {
                var results = searcher.Execute();
                totalItems = (int)results.TotalItemCount;
                var ids = results
                    .OrderByDescending(it => collectionCards.TryGetValue(int.Parse(it["CustomField.baseId"]), out var items) ? items.Sum(c => c.Amount) : 0)
                    .Select(it => int.Parse(it.Id))
                    .Skip(query.Skip)
                    .Take(query.Amount);
                return ids.ToArray();
            }
            else
            {
                var results = searcher.Execute(new QueryOptions(query.Skip, query.Amount));
                totalItems = (int)results.TotalItemCount;
                var ids = results.Select(it => int.Parse(it.Id));
                return ids.ToArray();
            }

            /*using var ctx = _umbracoContextFactory.EnsureUmbracoContext();
            var cards = new List<Card>();
            foreach (var id in ids)
            {
                var foundCard = _cardService.GetVariant(id);
                if (foundCard is null) continue;

                cards.Add(foundCard);
            }

            return cards.ToArray();*/
        }

        private IQuery GetQuery(IBooleanOperation operation, CardSearchFilterClauseType clauseType)
        {
            return clauseType switch
            {
                CardSearchFilterClauseType.OR => operation.Or(),
                CardSearchFilterClauseType.NOT => operation.Not(),
                _ => operation.And(),
            };
        }

        /*private string GetQueryForFilters(CardSearchFilterClause[] clauses)
        {
            var stringBuilder = new StringBuilder();
            foreach (var filterClause in clauses)
            {
                var filters = filterClause.Filters.Where(it => it.Values.Length > 0).ToArray();
                if (filters.Length == 0)
                {
                    continue;
                }

                foreach (var filter in filters)
                {
                    var actualValue = filter.Values.Select(it => it.Replace(" ", "")).ToArray();
                    switch (filter.Mode)
                    {
                        case CardSearchFilterMode.Include:
                            stringBuilder.Append($"")
                            searcher.And().GroupedOr([$"CustomField.{filter.Alias}"], actualValue);
                            break;
                        case CardSearchFilterMode.Exclude:
                            searcher.And().GroupedNot([$"CustomField.{filter.Alias}"], actualValue);
                            break;
                    }
                }

                //searcher.Not().NativeQuery("(CustomField.Type:seeker OR CustomField.Type:agent)");
                //searcher.And().Group(GetFiltersOperation(filters));
                //searcher.And().GroupedOr([$"CustomField.{filter.Alias}"], actualValue)
                //searcher.And(GetFiltersOperation(filters));
            }
        }*/

        // Every card document is indexed with __IndexType:content (see the base NativeQuery above),
        // so it's a safe "match all cards" anchor for scoping negations.
        private const string AnchorField = "__IndexType";
        private const string AnchorValue = "content";

        private Func<INestedQuery, INestedBooleanOperation> GetFiltersOperation(CardSearchFilter[] filters, ReadOnlyFieldDefinitionCollection fieldDefinitions)
        {
            // Filters within a clause are OR'd together. Positive filters are added as plain terms.
            // A negated filter can't just be a MUST_NOT term: in Lucene a purely-negative clause
            // matches nothing (and would poison the whole OR group). Instead each negated filter is
            // expressed as an anchored sub-group (+__IndexType:content -term) so the exclusion is
            // scoped to that term while still matching every other card, letting it OR correctly with
            // the positive filters. Because a sub-group can't be the first element of the group, we
            // always emit the positive filters first.
            var positives = filters.Where(f => !f.Negate).ToArray();
            var negatives = filters.Where(f => f.Negate).ToArray();

            return it =>
            {
                INestedBooleanOperation? nestedBoolean = null;
                foreach (var filter in positives)
                {
                    var query = nestedBoolean is null ? it : nestedBoolean.Or();
                    nestedBoolean = ApplyTerm(query, filter, fieldDefinitions);
                }

                if (nestedBoolean is null)
                {
                    // Only negated filters: anchor to all cards, then exclude each negated term.
                    // This resolves to "all cards except those matching any negated filter".
                    nestedBoolean = it.Field(AnchorField, AnchorValue);
                    foreach (var filter in negatives)
                    {
                        nestedBoolean = ApplyTerm(nestedBoolean.Not(), filter, fieldDefinitions);
                    }
                    return nestedBoolean;
                }

                foreach (var filter in negatives)
                {
                    nestedBoolean = nestedBoolean.Or(
                        inner => ApplyTerm(inner.Field(AnchorField, AnchorValue).Not(), filter, fieldDefinitions),
                        BooleanOperation.And);
                }

                return nestedBoolean;
            };
        }

        private static INestedBooleanOperation ApplyTerm(INestedQuery query, CardSearchFilter filter, ReadOnlyFieldDefinitionCollection fieldDefinitions)
        {
            var field = $"CustomField.{filter.Alias}";
            var actualValue = filter.Values.Select(it => it.Replace(" ", "")).ToArray();
            var isDoubleField = field == "CustomField.Usage"; //TODO: FIX!
            switch (filter.Mode)
            {
                case CardSearchFilterMode.Higher:
                    INestedBooleanOperation? higher = null;
                    foreach (var value in actualValue)
                    {
                        if (isDoubleField)
                        {
                            higher = query.RangeQuery<double>([field], min: double.Parse(value), null);
                        }
                        else
                        {
                            higher = query.RangeQuery<int>([field], min: int.Parse(value), null);
                        }
                        
                    }
                    return higher!;
                case CardSearchFilterMode.Lower:
                    INestedBooleanOperation? lower = null;
                    foreach (var value in actualValue)
                    {
                        if (isDoubleField)
                        {
                            lower = query.RangeQuery<double>([field], null, max: double.Parse(value));
                        }
                        else
                        {
                            lower = query.RangeQuery<int>([field], null, max: int.Parse(value));
                        }
                    }
                    return lower!;
                case CardSearchFilterMode.Range:
                    var minValue = int.Parse(actualValue[0]);
                    var maxValue = int.Parse(actualValue[1]);
                    return query.RangeQuery<int>([field], minValue, maxValue);
                case CardSearchFilterMode.Contains:
                default:
                    if (fieldDefinitions.TryGetValue(field, out var definition) && definition.Type == FieldDefinitionTypes.Integer)
                    {
                        return AnyOfNumbers(query, field, actualValue.Select(int.Parse).ToArray());
                    }
                    return query.GroupedOr([field], actualValue);
            }
        }

        // Numeric fields don't match text terms, so exact values are sent as one range per run of consecutive numbers.
        private static INestedBooleanOperation AnyOfNumbers(INestedQuery query, string field, int[] values)
        {
            INestedBooleanOperation? result = null;
            foreach (var (min, max) in ToConsecutiveRuns(values))
            {
                result = (result is null ? query : result.Or()).RangeQuery<int>([field], min, max);
            }
            return result!;
        }

        private static IEnumerable<(int Min, int Max)> ToConsecutiveRuns(int[] values)
        {
            var sorted = values.Distinct().Order().ToArray();
            var runStart = 0;
            for (var i = 1; i <= sorted.Length; i++)
            {
                if (i < sorted.Length && sorted[i] == sorted[i - 1] + 1) continue;
                yield return (sorted[runStart], sorted[i - 1]);
                runStart = i;
            }
        }
    }
}
