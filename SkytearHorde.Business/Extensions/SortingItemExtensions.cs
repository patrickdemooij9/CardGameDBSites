using SkytearHorde.Business.Services.Search;
using SkytearHorde.Entities.Generated;

namespace SkytearHorde.Business.Extensions
{
    public static class SortingItemExtensions
    {
        public static IEnumerable<CardSorting> ToCardSortings(this SortingItem sorting)
        {
            if (!string.IsNullOrWhiteSpace(sorting.ExamineField))
            {
                yield return new CardSorting(sorting.ExamineField) { IsDescending = sorting.Descending };
            }

            foreach (var field in sorting.ThenBy.ToItems<SortingField>().Where(it => !string.IsNullOrWhiteSpace(it.ExamineField)))
            {
                yield return new CardSorting(field.ExamineField) { IsDescending = field.Descending };
            }
        }
    }
}
