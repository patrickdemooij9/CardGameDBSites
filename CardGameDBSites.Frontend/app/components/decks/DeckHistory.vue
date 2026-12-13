<script setup lang="ts">
import type { CardDetailApiModel, DeckHistoryEntryApiModel } from "~/api/default";
import { PhCaretDown } from "@phosphor-icons/vue";
import { useCards } from "~/composables/useCards";
import { formatDay } from "~/components/meta/format";
import {
  describeEdits,
  describeEntryWithoutCardChanges,
  splitChanges,
  totalAmount,
  type DeckHistoryRow,
} from "~/helpers/DeckHistoryHelper";

const props = defineProps<{
  entries: DeckHistoryEntryApiModel[];
}>();

const cardsById = ref(new Map<number, CardDetailApiModel>());
const openVersions = ref(
  new Set(
    props.entries
      .filter((entry) => entry.changes.length > 0)
      .slice(0, 3)
      .map((entry) => entry.versionNumber),
  ),
);

watch(
  () => props.entries,
  async (entries) => {
    const ids = [...new Set(entries.flatMap((entry) => entry.changes.map((change) => change.cardId)))];
    const cards = await useCards().loadCardsByIds(ids);
    cardsById.value = new Map(
      cards.filter((card) => card.baseId !== undefined).map((card) => [card.baseId!, card]),
    );
  },
  { immediate: true },
);

const versions = computed(() =>
  props.entries.map((entry, index) => {
    const { added, removed } = splitChanges(entry.changes);
    return {
      entry,
      isLatest: index === 0,
      isLast: index === props.entries.length - 1,
      hasChanges: entry.changes.length > 0,
      added: sortRows(added),
      removed: sortRows(removed),
      addedTotal: totalAmount(added),
      removedTotal: totalAmount(removed),
      edits: describeEdits(entry),
    };
  }),
);

function cardName(cardId: number) {
  return cardsById.value.get(cardId)?.displayName ?? "Unknown card";
}

function sortRows(rows: DeckHistoryRow[]) {
  return [...rows].sort(
    (a, b) =>
      Number(a.isSideboard) - Number(b.isSideboard) ||
      cardName(a.cardId).localeCompare(cardName(b.cardId)),
  );
}

function toggle(versionNumber: number) {
  const next = new Set(openVersions.value);
  if (!next.delete(versionNumber)) next.add(versionNumber);
  openVersions.value = next;
}
</script>

<template>
  <div>
    <p class="mt-4 mb-5 text-xs text-ink-muted">
      Every published update to this deck, newest first.
    </p>
    <ol>
      <li v-for="version in versions" :key="version.entry.versionNumber" class="flex gap-4">
        <div class="flex w-3.5 shrink-0 flex-col items-center">
          <span
            class="mt-4 size-3 rounded-full"
            :class="version.isLatest ? 'bg-ink' : 'border-2 border-line bg-surface'"
          ></span>
          <span v-if="!version.isLast" class="w-0.5 grow bg-line"></span>
        </div>
        <div class="min-w-0 grow pb-4">
          <div class="rounded border border-line">
            <component
              :is="version.hasChanges ? 'button' : 'div'"
              class="flex min-h-11 w-full flex-wrap items-center gap-x-3 gap-y-1 px-3.5 py-2.5 text-left"
              :aria-expanded="version.hasChanges ? openVersions.has(version.entry.versionNumber) : undefined"
              @click="version.hasChanges && toggle(version.entry.versionNumber)"
            >
              <span class="font-bold">Version {{ version.entry.versionNumber }}</span>
              <span
                v-if="version.isLatest"
                class="rounded-full bg-ink px-2 text-xs font-semibold text-surface"
              >
                Latest
              </span>
              <span class="text-xs text-ink-muted">{{ formatDay(version.entry.createdDate) }}</span>
              <span v-if="version.hasChanges" class="ml-auto flex items-center gap-3">
                <span class="text-sm font-semibold text-positive">+{{ version.addedTotal }}</span>
                <span class="text-sm font-semibold text-negative">−{{ version.removedTotal }}</span>
                <PhCaretDown
                  :size="16"
                  class="text-ink-muted transition-transform"
                  :class="{ 'rotate-180': openVersions.has(version.entry.versionNumber) }"
                />
              </span>
              <span v-else class="ml-auto text-xs text-ink-muted">
                {{ describeEntryWithoutCardChanges(version.entry) }}
              </span>
            </component>
            <div
              v-if="version.hasChanges && openVersions.has(version.entry.versionNumber)"
              class="border-t border-line px-3.5 pb-3.5 pt-3"
            >
              <div class="grid gap-x-6 gap-y-3 sm:grid-cols-2">
                <div
                  v-for="column in [
                    { title: 'Added', rows: version.added, sign: '+', color: 'text-positive' },
                    { title: 'Removed', rows: version.removed, sign: '−', color: 'text-negative' },
                  ]"
                  :key="column.title"
                >
                  <p class="mb-1.5 text-xs font-bold uppercase tracking-wider" :class="column.color">
                    {{ column.title }}
                  </p>
                  <p v-if="column.rows.length === 0" class="py-1 text-xs text-ink-muted">
                    Nothing {{ column.title.toLowerCase() }}
                  </p>
                  <div
                    v-for="row in column.rows"
                    :key="`${row.cardId}-${row.isSideboard}`"
                    class="flex items-baseline gap-2.5 py-1 text-sm"
                  >
                    <span class="w-6 shrink-0 font-bold" :class="column.color">
                      {{ column.sign }}{{ row.amount }}
                    </span>
                    <span
                      v-cursor-image="cardsById.get(row.cardId)?.imageUrl"
                      :class="{ 'text-ink-muted': column.title === 'Removed' }"
                    >
                      {{ cardName(row.cardId) }}
                    </span>
                    <span v-if="row.countChange" class="whitespace-nowrap text-xs text-ink-muted">
                      {{ row.countChange }}
                    </span>
                    <span
                      v-if="row.isSideboard"
                      class="rounded border border-line px-1.5 text-xs text-ink-muted"
                    >
                      Sideboard
                    </span>
                  </div>
                </div>
              </div>
              <p v-if="version.edits.length > 0" class="mt-3 text-xs text-ink-muted">
                {{ version.edits.join(" · ") }}
              </p>
            </div>
          </div>
        </div>
      </li>
    </ol>
  </div>
</template>
