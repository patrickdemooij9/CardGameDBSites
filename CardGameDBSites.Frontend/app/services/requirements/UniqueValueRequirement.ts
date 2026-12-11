import {
  CardSearchFilterClauseType,
  CardSearchFilterMode,
  type CardDetailApiModel,
  type CardsQueryFilterClauseApiModel,
} from "~/api/default";
import type { IRequirement } from "./IRequirement";
import RequirementType from "./RequirementType";

export default class UniqueValueRequirement implements IRequirement {
  RequirementType: RequirementType = RequirementType.UniqueValue;

  IsValid(cards: CardDetailApiModel[], config: Record<string, any>): boolean {
    const seenValues = new Set<string>();
    for (const card of cards) {
      const values = card.attributes?.[config.ability] ?? [];
      if (values.some((value) => seenValues.has(value))) {
        return false;
      }
      values.forEach((value) => seenValues.add(value));
    }
    return true;
  }

  ToFilters(cards: CardDetailApiModel[], config: Record<string, any>): CardsQueryFilterClauseApiModel[] | undefined {
    const usedValues = [...new Set(cards.flatMap((card) => card.attributes?.[config.ability] ?? []))];
    if (usedValues.length === 0) {
      return undefined;
    }

    return [{
      clauseType: CardSearchFilterClauseType.AND,
      filters: [
        {
          alias: config.ability,
          values: usedValues,
          mode: CardSearchFilterMode.CONTAINS,
          negate: true,
        },
      ],
    }];
  }
}
