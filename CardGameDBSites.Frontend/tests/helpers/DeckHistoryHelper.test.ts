import { describe, expect, it } from "vitest";
import type { DeckHistoryEntryApiModel } from "~/api/default";
import {
  describeEntryWithoutCardChanges,
  splitChanges,
  totalAmount,
} from "~/helpers/DeckHistoryHelper";

function entry(overrides: Partial<DeckHistoryEntryApiModel>): DeckHistoryEntryApiModel {
  return {
    versionNumber: 2,
    createdDate: "2026-12-09T10:00:00Z",
    cardCount: 50,
    nameChanged: false,
    descriptionChanged: false,
    changes: [],
    ...overrides,
  };
}

describe("splitChanges", () => {
  it("puts increases in added and decreases in removed", () => {
    const { added, removed } = splitChanges([
      { cardId: 1, isSideboard: false, oldAmount: 0, newAmount: 2 },
      { cardId: 2, isSideboard: true, oldAmount: 1, newAmount: 0 },
    ]);

    expect(added).toEqual([{ cardId: 1, amount: 2, isSideboard: false, countChange: undefined }]);
    expect(removed).toEqual([{ cardId: 2, amount: 1, isSideboard: true, countChange: undefined }]);
  });

  it("shows the count change when a card stays in the deck", () => {
    const { added, removed } = splitChanges([
      { cardId: 1, isSideboard: false, oldAmount: 2, newAmount: 3 },
      { cardId: 2, isSideboard: false, oldAmount: 3, newAmount: 1 },
    ]);

    expect(added[0]).toMatchObject({ amount: 1, countChange: "2 → 3" });
    expect(removed[0]).toMatchObject({ amount: 2, countChange: "3 → 1" });
    expect(totalAmount(removed)).toBe(2);
  });
});

describe("describeEntryWithoutCardChanges", () => {
  it("describes the first version as the publish", () => {
    expect(describeEntryWithoutCardChanges(entry({ versionNumber: 1 }))).toBe(
      "Deck published · 50 cards",
    );
  });

  it("lists the non-card edits", () => {
    expect(
      describeEntryWithoutCardChanges(entry({ nameChanged: true, descriptionChanged: true })),
    ).toBe("No card changes · renamed · description edited");
  });
});
