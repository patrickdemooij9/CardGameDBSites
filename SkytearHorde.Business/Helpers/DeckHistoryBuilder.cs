using SkytearHorde.Entities.Models.Business;

namespace SkytearHorde.Business.Helpers
{
    public static class DeckHistoryBuilder
    {
        public static DeckHistoryEntry[] Build(IEnumerable<DeckHistoryVersion> versionsOldestFirst)
        {
            var entries = new List<DeckHistoryEntry>();
            DeckHistoryVersion? previous = null;
            var previousAmounts = new Dictionary<(int CardId, bool IsSideboard), int>();

            foreach (var version in versionsOldestFirst)
            {
                var amounts = ToAmounts(version.Cards);
                var changes = previous is null ? [] : Diff(previousAmounts, amounts);
                var nameChanged = previous is not null && previous.Name != version.Name;
                var descriptionChanged = previous is not null && (previous.Description ?? "") != (version.Description ?? "");

                if (previous is null || changes.Length > 0 || nameChanged || descriptionChanged)
                {
                    entries.Add(new DeckHistoryEntry
                    {
                        VersionNumber = entries.Count + 1,
                        CreatedDate = version.CreatedDate,
                        CardCount = amounts.Where(it => !it.Key.IsSideboard).Sum(it => it.Value),
                        NameChanged = nameChanged,
                        DescriptionChanged = descriptionChanged,
                        Changes = changes
                    });
                }

                previous = version;
                previousAmounts = amounts;
            }

            entries.Reverse();
            return [.. entries];
        }

        private static Dictionary<(int CardId, bool IsSideboard), int> ToAmounts(IEnumerable<DeckHistoryCard> cards)
        {
            return cards
                .GroupBy(it => (it.CardId, it.IsSideboard))
                .ToDictionary(it => it.Key, it => it.Sum(card => card.Amount));
        }

        private static DeckCardChange[] Diff(Dictionary<(int CardId, bool IsSideboard), int> before, Dictionary<(int CardId, bool IsSideboard), int> after)
        {
            return [.. before.Keys.Union(after.Keys)
                .Select(key => new DeckCardChange(key.CardId, key.IsSideboard, before.GetValueOrDefault(key), after.GetValueOrDefault(key)))
                .Where(it => it.OldAmount != it.NewAmount)
                .OrderBy(it => it.IsSideboard)
                .ThenBy(it => it.CardId)];
        }
    }
}
