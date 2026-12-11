using SkytearHorde.Entities.Constants;
using SkytearHorde.Entities.Enums;
using SkytearHorde.Entities.Interfaces;
using SkytearHorde.Entities.Models.Business;

namespace SkytearHorde.Entities.Requirements
{
    public class ComputedRequirement : ISquadRequirement
    {
        private readonly ComputedRequirementConfig _config;

        public string Alias => RequirementConstants.ComputedAlias;

        public ComputedRequirement(ComputedRequirementConfig config)
        {
            _config = config;
        }

        public bool IsValid(Card[] cards)
        {
            var matchingFirstAbility = cards.Where(it => _config.FirstAbilityRequirement?.IsValid([it]) ?? true).ToArray();
            var matchingSecondAbility = cards.Where(it => _config.SecondAbilityRequirement?.IsValid([it]) ?? true).ToArray();

            // Nothing to compare yet while one side is still empty, e.g. a squad without its primary unit.
            if (matchingFirstAbility.Length == 0 || matchingSecondAbility.Length == 0) return true;

            var firstValue = GetComputedValue(matchingFirstAbility.Select(it => GetNumericValue(it, _config.FirstAbilityValue)), _config.FirstAbilityType);
            var secondValue = GetComputedValue(matchingSecondAbility.Select(it => GetNumericValue(it, _config.SecondAbilityValue)), _config.SecondAbilityType);
            return CompareValues(firstValue, secondValue, _config.Comparison);
        }

        private static int GetNumericValue(Card card, string ability)
        {
            var value = card.GetMultipleCardAttributeValue(ability)?.FirstOrDefault();
            return int.TryParse(value, out var parsedValue) ? parsedValue : 0;
        }

        private int GetComputedValue(IEnumerable<int> values, ComputedType computedType)
        {
            switch (computedType)
            {
                case ComputedType.Sum:
                    return values.Sum();
                case ComputedType.Count:
                    return values.Count();
            }
            return 0;
        }

        private bool CompareValues(int firstValue, int secondValue, ComputedComparisonType comparisonType)
        {
            switch (comparisonType)
            {
                case ComputedComparisonType.Equal:
                    return firstValue == secondValue;
                case ComputedComparisonType.HigherThan:
                    return firstValue >= secondValue;
                case ComputedComparisonType.LowerThan:
                    return firstValue <= secondValue;
            }
            return false;
        }
    }
}
