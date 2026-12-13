<script setup lang="ts">
import type { DeckDetailContentModel } from "~/api/umbraco";
import DeckService from "~/services/DeckService";
import SetService from "~/services/SetService";
import DeckLike from "../decks/DeckLike.vue";
import type {
  CardDetailApiModel,
  CommentViewModel,
  DeckCardApiModel,
  DeckCardGroupApiModel,
  DeckHistoryEntryApiModel,
  SetViewModel,
} from "~/api/default";
import DeckHistory from "../decks/DeckHistory.vue";
import { formatDay } from "~/components/meta/format";
import { GetValidCards } from "~/services/requirements/RequirementService";
import DeckAction from "../decks/DeckAction.vue";
import CmsImage from "~/components/shared/CmsImage.vue";
import { useCards } from "~/composables/useCards";
import { useCollection } from "~/composables/useCollection";
import { useMembers } from "~/composables/useMembers";
import { useSite } from "~/composables/useSite";
import { useAppToast } from "~/composables/useAppToast";
import { GetCardValue } from "~/helpers/CardHelper";
import CommentSection from "../comments/CommentSection.vue";
import { PhClockCounterClockwise, PhDotsThree } from "@phosphor-icons/vue";
import DeckDetailCardModal from "../decks/DeckDetailCardModal.vue";
import DeckCardGroup from "../decks/DeckCardGroup.vue";
import NotLegalIcon from "../decks/NotLegalIcon.vue";
import { useAccountStore } from "~/stores/AccountStore";
import { getEditDeckUrl } from "~/helpers/DeckUrlHelper";
import {
  buildBreadcrumbSchema,
  buildWebPageSchema,
  toAbsoluteUrl,
} from "~/helpers/StructuredDataHelper";

console.time("page-render");

defineProps<{
  content: DeckDetailContentModel;
}>();

const route = useRoute();
const router = useRouter();
let slug = route.params.slug as string[];
const deckId = Number.parseInt(slug[slug.length - 1]!);

console.time("fetch-deck");
const deck = await new DeckService().get(deckId);
console.timeEnd("fetch-deck");
if (!deck || deck === null) {
  throw createError({
    statusCode: 404,
    statusMessage: "Resource Not Found",
  });
}

console.time("fetch-related-data");
const accountService = useAccountStore();
const collectionService = useCollection();
const appToast = useAppToast();
const siteSettings = await useSite().getSettings();
const deckSettings = await useSite().getDeckTypeSettings(deck.typeId!);
const comments = ref(await useComments().loadCommentsByDeckId(deckId));
const cards = await useCards().loadCardsByIds(
  deck.cards
    ?.sort((a, b) => (a.slotId ?? 0) - (b.slotId ?? 0))
    .map((card) => card.cardId!) ?? [],
);
const sideboardCards = await useCards().loadCardsByIds(
  deck.sideboard
    ?.sort((a, b) => (a.slotId ?? 0) - (b.slotId ?? 0))
    .map((card) => card.cardId!) ?? [],
);
const childCardIds = [
  ...new Set(deck.cards?.flatMap((deckCard) => deckCard.children ?? []) ?? []),
];
const childCards = await useCards().loadCardsByIds(childCardIds);
const childCardsById = new Map(
  childCards
    .filter(
      (card): card is CardDetailApiModel & { baseId: number } =>
        card.baseId !== undefined,
    )
    .map((card) => [card.baseId, card]),
);
const mainCards = GetValidCards(
  cards,
  deckSettings!.mainCardRequirements ?? [],
);
// Hero cards for the shareable deck image — the same main-card rule the page already uses.
const heroCardIds = mainCards
  .map((card) => card.baseId)
  .filter((id): id is number => id !== undefined);
const mainCardsWithChildren = computed(() =>
  mainCards.map((mainCard) => ({
    mainCard,
    children:
      deck.cards
        ?.find((deckCard) => deckCard.cardId === mainCard.baseId)
        ?.children?.map((childId) => childCardsById.get(childId))
        .filter(
          (child): child is CardDetailApiModel & { baseId: number } =>
            child !== undefined,
        ) ?? [],
  })),
);

// Judged from the cards, so an owner viewing an unpublished draft sees the draft's state.
const hasRotatedCards = [...cards, ...sideboardCards, ...childCards].some(
  (card) => card.nonLegalDeckTypes?.includes(deck.typeId),
);

const sets = ref<SetViewModel[]>([]);
const setService = new SetService();
const uniqueSetIds = [
  ...new Set(
    cards.map((c) => c.setId).filter((id): id is number => id != null),
  ),
];
await Promise.all(
  uniqueSetIds.map((setId) =>
    setService.getById(setId).then((set) => {
      if (set) sets.value.push(set);
    }),
  ),
);

console.timeEnd("fetch-related-data");

console.time("member");
let createdBy = "Anonymous";
if (deck.createdBy) {
  createdBy = (await useMembers().loadMembersByIds([deck.createdBy]))[0]!
    .displayName;
}
console.timeEnd("member");

const requestUrl = useRequestURL();
const pageUrl = `${requestUrl.origin}${requestUrl.pathname}`;
const deckImageUrl = toAbsoluteUrl(mainCards[0]?.imageUrl?.url, requestUrl.origin);
useJsonLd([
  buildWebPageSchema(pageUrl, deck.name, { mainEntity: { "@id": `${pageUrl}#deck` } }),
  {
    "@type": "CreativeWork",
    "@id": `${pageUrl}#deck`,
    url: pageUrl,
    name: deck.name,
    ...(deckSettings?.displayName ? { genre: deckSettings.displayName } : {}),
    ...(deck.createdBy ? { author: { "@type": "Person", name: createdBy } } : {}),
    dateCreated: deck.createdDate,
    dateModified: deck.updatedDate,
    ...(deckImageUrl ? { image: deckImageUrl } : {}),
    about: mainCards.map((card) => ({ "@type": "Thing", name: card.displayName })),
    interactionStatistic: {
      "@type": "InteractionCounter",
      interactionType: "https://schema.org/LikeAction",
      userInteractionCount: deck.amountOfLikes,
    },
  },
  buildBreadcrumbSchema(requestUrl.origin, requestUrl.pathname, deck.name),
]);

// The CMS meta handler only sees published decks; the deck API returns a draft only to its owner.
if (!deck.isPublished) {
  const draftTitle = `${deck.name} | ${siteSettings.siteName}`;
  const draftDescription = `A ${siteSettings.siteName} deck: ${deck.name}`;
  useSeoMeta({
    title: draftTitle,
    description: draftDescription,
    ogTitle: draftTitle,
    ogDescription: draftDescription,
  });
}

const isLoggedIn = ref(false);
const collectionMode = ref(false);
const deckDisplayMode = ref(deckSettings.allowedDisplays?.[0] ?? 'text');
const isCreatingPreset = ref(false);
const showActionsDropdown = ref(false);
const selectedCardIndex = ref<number | undefined>(undefined);
const activeTab = ref<"decklist" | "history">("decklist");
const history = ref<DeckHistoryEntryApiModel[]>([]);
const decklistSection = ref<HTMLElement>();

function showHistory() {
  activeTab.value = "history";
  decklistSection.value?.scrollIntoView({ behavior: "smooth", block: "start" });
}
const isAdmin = computed(() => accountService.member?.isAdmin === true);
const isOwner = computed(() => {
  const member = accountService.member;
  return member && deck.createdBy && member.id === deck.createdBy;
});
const groupedDeckCards = computed(() =>
  (deckSettings?.groupings ?? []).flatMap((group) =>
    getCardsInGroup(group, cards, deck.cards),
  ),
);
const hasDecklistCards = computed(() =>
  (deckSettings?.groupings ?? []).some(
    (group) => getCardsInGroup(group, cards, deck.cards).length > 0,
  ),
);
const hasSideboardCards = computed(
  () =>
    deck.sideboard != null &&
    deck.sideboard.length > 0 &&
    (deckSettings?.groupings ?? []).some(
      (group) => getCardsInGroup(group, sideboardCards, deck.sideboard).length > 0,
    ),
);
const showDecklistSection = computed(
  () => hasDecklistCards.value || hasSideboardCards.value,
);
const selectedCard = computed(() =>
  selectedCardIndex.value === undefined
    ? undefined
    : groupedDeckCards.value[selectedCardIndex.value],
);
function canNavigatePrevious() {
  return selectedCardIndex.value !== undefined && selectedCardIndex.value > 0;
}
function canNavigateNext() {
  return (
    selectedCardIndex.value !== undefined &&
    selectedCardIndex.value < groupedDeckCards.value.length - 1
  );
}
const previousCardName = computed(() => {
  if (!canNavigatePrevious()) {
    return undefined;
  }

  return groupedDeckCards.value[selectedCardIndex.value! - 1]?.displayName;
});
const nextCardName = computed(() => {
  if (!canNavigateNext()) {
    return undefined;
  }

  return groupedDeckCards.value[selectedCardIndex.value! + 1]?.displayName;
});

onMounted(async () => {
  isLoggedIn.value = await accountService.checkLogin();
  if (isLoggedIn.value) {
    collectionService.loadCards(deck.cards?.map((card) => card.cardId!) ?? []);
  }

  new DeckService().viewDeck(deckId);
  new DeckService().getHistory(deckId).then((entries) => (history.value = entries));

  document.addEventListener("click", handleOutsideClick);
});

onUnmounted(() => {
  document.removeEventListener("click", handleOutsideClick);
});

function handleOutsideClick(event: MouseEvent) {
  const target = event.target as HTMLElement;
  if (!target.closest(".actions-dropdown")) {
    showActionsDropdown.value = false;
  }
}

function getCardsInGroup(
  group: DeckCardGroupApiModel,
  cardsList: CardDetailApiModel[],
  deckCards?: DeckCardApiModel[] | null,
): CardDetailApiModel[] {
  let baseCards = cardsList;
  // When the group is bound to a specific deck group id, only show the cards
  // that belong to that group; otherwise fall back to requirement filtering.
  if (group.groupId) {
    const cardIdsInGroup = new Set(
      (deckCards ?? [])
        .filter((deckCard) => (deckCard.groupId ?? 0) === group.groupId)
        .map((deckCard) => deckCard.cardId),
    );
    baseCards = baseCards.filter(
      (card) => card.baseId != null && cardIdsInGroup.has(card.baseId),
    );
  }
  const groupCards = GetValidCards(baseCards, group.requirements ?? []);
  if (group.sorting && group.sorting.length > 0) {
    return groupCards.sort((a, b) => {
      const aValue = GetCardValue<string>(a, group.sorting![0]!);
      const bValue = GetCardValue<string>(b, group.sorting![0]!);

      if (Number.isNaN(aValue) || Number.isNaN(bValue)) {
        return (aValue as string).localeCompare(bValue as string);
      }
      return Number.parseInt(aValue!) - Number.parseInt(bValue!);
    });
  }
  return groupCards;
}

function getCollectionCount(cardId: number) {
  return (
    collectionService
      .getCards(cardId)
      ?.reduce((sum, card) => sum + (card.amount ?? 0), 0) ?? 0
  );
}

const missingCardsString = computed(() => {
  const parts: string[] = [];
  deck.cards?.forEach((deckCard) => {
    const card = cards.find((c) => c.baseId === deckCard.cardId);
    if (!card) return;
    const needed = deckCard.amount ?? 0;
    const owned = isLoggedIn.value ? getCollectionCount(deckCard.cardId!) : 0;
    const missing = needed - owned;
    if (missing > 0) {
      const set = sets.value.find((s) => s.id === card.setId);
      const setCode = set?.code ?? "";
      parts.push(`${missing} ${card.displayName?.replace(',', ' -')} [${setCode}]`);
    }
  });
  return parts.join("||");
});

function handleCommentAdded(comment: string) {
  useComments()
    .saveCommentByDeckId(deckId, comment)
    .then((loadedComment) => {
      comments.value.push(loadedComment);
    });
}

function handleCommentDeleted(comment: CommentViewModel) {
  comments.value = comments.value.filter((c) => c.id !== comment.id);
  useComments().deleteDeckComment(comment.id);
}

async function handleDeleteDeck() {
  if (!deck.id || !confirm("Are you sure you want to delete this deck?"))
    return;

  await new DeckService().deleteDeck(deck.id);
  router.push("/account/decks");
}

async function handleCreatePresetFromDeck() {
  if (!deck.id || isCreatingPreset.value) return;

  isCreatingPreset.value = true;
  try {
    await collectionService.createPresetFromDeck(deck.id);
    appToast.success("Preset created from decklist.");
  } catch {
    appToast.error("Could not create a preset from this deck.");
  } finally {
    isCreatingPreset.value = false;
  }
}

function openCardPopup(card: CardDetailApiModel) {
  const cardIndex = groupedDeckCards.value.findIndex(
    (item) => item.baseId === card.baseId,
  );
  if (cardIndex < 0) {
    console.warn(
      `Could not find card with base id ${card.baseId} in grouped deck cards.`,
    );
    return;
  }
  selectedCardIndex.value = cardIndex;
}

function closeCardPopup() {
  selectedCardIndex.value = undefined;
}

function goToPreviousCard() {
  if (!canNavigatePrevious()) return;
  selectedCardIndex.value = selectedCardIndex.value! - 1;
}

function goToNextCard() {
  if (!canNavigateNext()) return;
  selectedCardIndex.value = selectedCardIndex.value! + 1;
}

console.timeEnd("page-render");
</script>

<template>
  <div class="container px-4 py-4 md:px-8">
    <div class="p-4 bg-surface rounded">
      <div class="flex">
        <div class="grow">
          <h1 class="text-lg pb-0">{{ deck.name }}</h1>
          <p class="text-xs">By {{ createdBy }}</p>
          <div class="flex align-center gap-2 mt-2">
            <p class="flex items-center gap-1 border rounded py-1 px-2">
              {{ deckSettings?.displayName }}
              <NotLegalIcon v-if="hasRotatedCards" />
            </p>
            <div id="deck-like-@deck.Id">
              <DeckLike :deck="deck"></DeckLike>
            </div>
            <button
              v-if="history.length > 1"
              class="flex items-center gap-1.5 border rounded py-1 px-2 text-ink-muted hover:bg-canvas"
              @click="showHistory"
            >
              <PhClockCounterClockwise :size="16" />
              Updated {{ formatDay(history[0]!.createdDate) }} · version
              {{ history[0]!.versionNumber }}
            </button>
          </div>
        </div>

        <div class="shrink-0 flex gap-2 items-start">
          <button
            v-if="isAdmin"
            class="border rounded px-2 py-1 hover:bg-canvas disabled:opacity-60 disabled:cursor-not-allowed"
            :disabled="isCreatingPreset"
            @click="handleCreatePresetFromDeck"
          >
            {{ isCreatingPreset ? "Creating..." : "Create preset" }}
          </button>
          <div v-if="isOwner" class="relative actions-dropdown">
            <button
              class="border rounded px-2 py-1 hover:bg-canvas"
              @click="showActionsDropdown = !showActionsDropdown"
            >
              <PhDotsThree :size="20" />
            </button>
            <div
              v-if="showActionsDropdown"
              class="absolute right-0 mt-1 bg-surface border rounded shadow-lg z-10 min-w-32"
            >
              <button
                class="block w-full text-left px-4 py-2 hover:bg-canvas"
                @click="
                  router.push(getEditDeckUrl(siteSettings.createDeckUrl, deck.id!));
                  showActionsDropdown = false;
                "
              >
                Edit
              </button>
              <button
                class="block w-full text-left px-4 py-2 text-red-600 dark:text-red-400 hover:bg-canvas"
                @click="
                  showActionsDropdown = false;
                  handleDeleteDeck();
                "
              >
                Delete
              </button>
            </div>
          </div>
          <p
            v-if="deck.price"
            class="bg-green-600 px-2.5 py-1.5 rounded-md text-white cursor-pointer"
            onclick="document.querySelector('#buyCardsForm').submit()"
          >
            ${{ deck.price?.marketPrice.toFixed(2) }}
          </p>
        </div>
      </div>

      <div class="flex flex-wrap justify-center gap-4 mt-8" v-if="!deckSettings.hideHeader">
        <div
          v-for="mainCardWithChildren in mainCardsWithChildren"
          :class="{ 'w-2/5': mainCards.length > 1 }"
          :key="mainCardWithChildren.mainCard.baseId"
          class="md:w-max"
        >
          <CmsImage
            class="w-48"
            width="192"
            :src="mainCardWithChildren.mainCard.imageUrl"
            :alt="mainCardWithChildren.mainCard.displayName"
          />
          <p class="text-center">
            <small>{{ mainCardWithChildren.mainCard.displayName }}</small>
          </p>
          <div
            v-if="mainCardWithChildren.children.length > 0"
            class="mt-2 flex flex-wrap justify-center gap-2"
          >
            <div
              v-for="childCard in mainCardWithChildren.children"
              :key="childCard.baseId"
              v-cursor-image="childCard.imageUrl"
              class="rounded-full border border-gray-300 bg-canvas px-2 py-1 text-xs"
            >
              <span>{{ childCard.displayName }}</span>
            </div>
          </div>
        </div>
      </div>

      <div class="flex flex-col md:flex-row gap-8 mt-8">
        <div ref="decklistSection" class="md:w-2/3 shrink-0 scroll-mt-4">
          <div
            v-if="showDecklistSection"
            class="flex flex-col md:flex-row align-center justify-between gap-4"
          >
            <div v-if="history.length > 0" role="tablist" class="flex gap-6">
              <button
                v-for="tab in [
                  { id: 'decklist', label: 'Decklist' },
                  { id: 'history', label: 'History' },
                ] as const"
                :key="tab.id"
                role="tab"
                :aria-selected="activeTab === tab.id"
                class="flex items-center gap-2 text-lg"
                :class="activeTab === tab.id ? 'font-semibold' : 'text-ink-muted hover:text-ink'"
                @click="activeTab = tab.id"
              >
                <span
                  class="decoration-2 underline-offset-[10px]"
                  :class="{ underline: activeTab === tab.id }"
                >
                  {{ tab.label }}
                </span>
                <span
                  v-if="tab.id === 'history'"
                  class="rounded-full bg-canvas px-2 text-xs font-semibold text-ink"
                >
                  {{ history.length }}
                </span>
              </button>
            </div>
            <h2 v-else class="text-lg">Decklist</h2>
            <div v-if="activeTab === 'decklist'" class="flex gap-4 flex-col md:flex-row md:items-center">
              <div class="flex gap-2 items-center" v-if="(deckSettings.allowedDisplays ?? []).length > 1">
                <label for="deck-display-mode">Display</label>
                <select
                  id="deck-display-mode"
                  v-model="deckDisplayMode"
                  class="border rounded px-2 py-1"
                >
                  <option v-for="option in deckSettings.allowedDisplays ?? []" :value="option">{{ option }}</option>
                </select>
              </div>
              <div v-if="isLoggedIn" class="flex gap-2 items-center">
                <input
                  type="checkbox"
                  id="compare-collection"
                  v-model="collectionMode"
                />
                <label for="compare-collection">Compare with collection</label>
              </div>
            </div>
          </div>
          <hr class="my-2" />
          <DeckHistory v-if="activeTab === 'history'" :entries="history" />
          <div v-else class="flex md:flex-row flex-col gap-4 text-xs">
            <DeckAction
              v-for="action in deckSettings?.actions"
              :deck="deck"
              :action="action"
              :cards="cards"
              :settings="deckSettings ?? undefined"
              :hero-card-ids="heroCardIds"
              :missing-cards-string="
                action.type === 'DeckMissingCardsExport'
                  ? missingCardsString
                  : undefined
              "
            ></DeckAction>
          </div>
          <template v-if="showDecklistSection && activeTab === 'decklist'">
            <template
              v-for="group in deckSettings?.groupings"
              :key="group.header"
            >
              <DeckCardGroup
                :group="group"
                :cards="cards"
                :settings="deckSettings"
                :deck-cards="deck.cards"
                :deck-display-mode="deckDisplayMode"
                :collection-mode="collectionMode"
                :cost-image-url="deckSettings?.costImageUrl"
                :render-cost-on-image="deckSettings?.renderCostOnImage"
                :deck-type-id="deck.typeId"
                @card-click="openCardPopup"
              />
            </template>
            <div
              v-if="deck.sideboard && deck.sideboard.length > 0"
              class="mt-4"
            >
              <hr />
              <h3 class="text-lg mt-2">Sideboard</h3>
              <template
                v-for="group in deckSettings?.groupings"
                :key="group.header"
              >
                <DeckCardGroup
                  :group="group"
                  :cards="sideboardCards"
                  :settings="deckSettings"
                  :deck-cards="deck.sideboard"
                  :deck-display-mode="deckDisplayMode"
                  :collection-mode="collectionMode"
                  :cost-image-url="deckSettings?.costImageUrl"
                  :render-cost-on-image="deckSettings?.renderCostOnImage"
                  :deck-type-id="deck.typeId"
                  @card-click="openCardPopup"
                />
              </template>
            </div>
          </template>
        </div>
        <div v-if="deck.description">
          <h2 class="text-lg pb-2">Description</h2>
          <div class="content">
            {{ deck.description }}
          </div>
        </div>
      </div>

      <div class="pt-4">
        <CommentSection
          :comments="comments"
          @add-comment="handleCommentAdded"
          @delete-comment="handleCommentDeleted"
        ></CommentSection>
      </div>
    </div>

    <DeckDetailCardModal
      v-if="selectedCard"
      :selected-card="selectedCard"
      :previous-card-name="previousCardName"
      :next-card-name="nextCardName"
      @close="closeCardPopup"
      @previous="goToPreviousCard"
      @next="goToNextCard"
    />
  </div>
</template>
