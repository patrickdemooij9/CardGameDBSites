import {
  RestrictionType,
  type CardDetailApiModel,
  type CardsQueryFilterClauseApiModel,
} from "~/api/default";
import {
  ComputedComparisonType,
  ComputedType,
} from "~/components/decks/deckBuilder/DeckBuilderModels";
import type { IRequirement } from "./IRequirement";
import RequirementType from "./RequirementType";
import { GetValidCards } from "./RequirementService";

interface NestedRequirementConfig {
  type: string;
  alias?: string;
  config: Record<string, any>;
}

function getMatchingCards(cards: CardDetailApiModel[], requirement: NestedRequirementConfig | undefined) {
  if (!requirement) {
    return cards;
  }
  return GetValidCards(cards, [{
    ...requirement,
    alias: requirement.alias ?? requirement.type,
    restrictionType: RestrictionType.HARD,
  }]);
}

function getNumericValue(card: CardDetailApiModel, ability: string) {
  const parsed = Number.parseInt(card.attributes?.[ability]?.[0] ?? "");
  return Number.isNaN(parsed) ? 0 : parsed;
}

function compute(cards: CardDetailApiModel[], ability: string, type: ComputedType) {
  if (type === ComputedType.Count) {
    return cards.length;
  }
  return cards.reduce((total, card) => total + getNumericValue(card, ability), 0);
}

function compare(first: number, second: number, comparison: ComputedComparisonType) {
  switch (comparison) {
    case ComputedComparisonType.Equal:
      return first === second;
    case ComputedComparisonType.HigherThan:
      return first >= second;
    case ComputedComparisonType.LowerThan:
      return first <= second;
  }
  return false;
}

export default class ComputedRequirement implements IRequirement {
  RequirementType: RequirementType = RequirementType.Computed;

  IsValid(cards: CardDetailApiModel[], config: Record<string, any>): boolean {
    const firstCards = getMatchingCards(cards, config.firstAbilityRequirement);
    const secondCards = getMatchingCards(cards, config.secondAbilityRequirement);
    // Mirrors the backend: nothing to compare while one side is still empty.
    if (firstCards.length === 0 || secondCards.length === 0) {
      return true;
    }

    return compare(
      compute(firstCards, config.firstAbilityValue, config.firstAbilityCompute),
      compute(secondCards, config.secondAbilityValue, config.secondAbilityCompute),
      config.comparison,
    );
  }

  ToFilters(): CardsQueryFilterClauseApiModel[] | undefined {
    return undefined;
  }
}
