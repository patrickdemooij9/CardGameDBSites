import type {
  DeckCardChangeApiModel,
  DeckHistoryEntryApiModel,
} from "~/api/default";

export type DeckHistoryRow = {
  cardId: number;
  amount: number;
  isSideboard: boolean;
  countChange?: string;
};

export function splitChanges(changes: DeckCardChangeApiModel[]) {
  const added: DeckHistoryRow[] = [];
  const removed: DeckHistoryRow[] = [];
  for (const change of changes) {
    const row: DeckHistoryRow = {
      cardId: change.cardId,
      amount: Math.abs(change.newAmount - change.oldAmount),
      isSideboard: change.isSideboard,
      countChange:
        change.oldAmount > 0 && change.newAmount > 0
          ? `${change.oldAmount} → ${change.newAmount}`
          : undefined,
    };
    (change.newAmount > change.oldAmount ? added : removed).push(row);
  }
  return { added, removed };
}

export function totalAmount(rows: DeckHistoryRow[]) {
  return rows.reduce((sum, row) => sum + row.amount, 0);
}

export function describeEdits(entry: DeckHistoryEntryApiModel) {
  const edits: string[] = [];
  if (entry.nameChanged) edits.push("Renamed");
  if (entry.descriptionChanged) edits.push("Description edited");
  return edits;
}

export function describeEntryWithoutCardChanges(entry: DeckHistoryEntryApiModel) {
  if (entry.versionNumber === 1) {
    return `Deck published · ${entry.cardCount} cards`;
  }
  return ["No card changes", ...describeEdits(entry).map((edit) => edit.toLowerCase())].join(" · ");
}
