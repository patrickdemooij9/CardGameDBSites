<script setup lang="ts">
import type { CardDetailApiModel } from "~/api/default";
import type { DeckTypeSettingsApiModel } from "~/api/default";
import DeckBuilderCardModal from "./DeckBuilderCardModal.vue";
import DeckBuilderCardsTab from "./DeckBuilderCardsTab.vue";
import DeckBuilderTab from "./DeckBuilderTab";
import DeckBuilderDeckTab from "./DeckBuilderDeckTab.vue";
import type { CreateDeckModel } from "./models/CreateDeckModel";
import { useSite } from "~/composables/useSite";
import DeckService from "~/services/DeckService";
import type { CreateDeckSelectedArea } from "./models/CreateDeckSelectedArea";
import type { OverviewFilterModel } from "~/components/overviews/OverviewFilterModel";
import { getDeckDetailUrl } from "~/helpers/DeckUrlHelper";
import { useAppToast } from "~/composables/useAppToast";

const props = defineProps<{
  typeId: number
  filters: OverviewFilterModel[]
}>();

const route = useRoute();
const router = useRouter();
const appToast = useAppToast();
const isLoading = ref(true);
let deckId: number | undefined = undefined;
if (route.query["id"]) {
  const query = route.query["id"];
  if (!Array.isArray(query)) {
    deckId = parseInt(query);
  }
}

const deckSettings = await useSite().getDeckBuilderSettings(props.typeId, deckId)!;
const deckTypeSettings = ref<DeckTypeSettingsApiModel | undefined>(undefined);

if (deckSettings.typeId) {
  deckTypeSettings.value = await useSite().getDeckTypeSettings(deckSettings.typeId);
}
isLoading.value = false;

const currentTab = ref<DeckBuilderTab>(DeckBuilderTab.Deck);
const selectedCard = ref<CardDetailApiModel>();
const selectedArea = ref<CreateDeckSelectedArea>();
const deck = ref<CreateDeckModel>(deckSettings);

const ignorePassiveFilters = ref(false);
const collectionOnlyMode = ref(false);
const isSubmitting = ref(false);

function selectFirstOpenSlot() {
  for (const group of deck.value.groups) {
    for (const slot of group.slots) {
      if (!slot.isFull()) {
        selectedArea.value = { group, slot };
        return;
      }
    }
  }

  const firstGroup = deck.value.groups[0]!;
  selectedArea.value = { group: firstGroup, slot: firstGroup.slots[0]! };
}

selectFirstOpenSlot();

function clickTab(tab: DeckBuilderTab) {
  currentTab.value = tab;
}

function selectCard(card: CardDetailApiModel) {
  selectedCard.value = card;
}

function selectSlot(
  value: CreateDeckSelectedArea
) {
  selectedArea.value = value;
  clickTab(DeckBuilderTab.Cards);
}

async function submitForm(publish: boolean) {
  isSubmitting.value = true;
  let result: number;
  try {
    result = await new DeckService().post(deck.value, publish);
  } catch {
    isSubmitting.value = false;
    appToast.error(`Could not ${publish ? "publish" : "save"} this deck. Please try again.`);
    return;
  }
  router.push(getDeckDetailUrl(deckTypeSettings.value?.overviewUrl, result));
}

async function convertDeck(typeId: number) {
  const site = useSite();
  try {
    const [convertedDeck, settings] = await Promise.all([
      site.convertDeckBuilderModel(deck.value, typeId),
      site.getDeckTypeSettings(typeId),
    ]);
    deck.value = convertedDeck;
    deckTypeSettings.value = settings;
  } catch {
    appToast.error("Could not convert this deck.");
    return;
  }

  selectFirstOpenSlot();
  appToast.success(
    `Deck converted to ${deckTypeSettings.value?.displayName}. Save or publish to keep it.`,
  );
}

function handleScroll() {
  const panel = document.getElementById("squad-panel");
  if (!panel) return;
  if (document.body.scrollTop > 56 || document.documentElement.scrollTop > 56) {
    panel.classList.add("scrolled");
  } else {
    panel.classList.remove("scrolled");
  }
}

const toRemove = router.beforeEach((to, from, next) => {
  if (from.fullPath === route.fullPath && !isSubmitting.value) {
    if (confirm("Are you sure you want to leave this page?")) {
      next();
    } else {
      next(false);
    }
  } else {
    next();
  }
});

function beforeUnload(e: BeforeUnloadEvent) {
  if (isSubmitting.value) return;
  e.preventDefault();
  e.returnValue = "";
}

onMounted(() => {
  window.addEventListener("scroll", handleScroll);
  window.addEventListener("beforeunload", beforeUnload);
});

onUnmounted(() => {
  window.removeEventListener("scroll", handleScroll);
  window.removeEventListener("beforeunload", beforeUnload);
  toRemove();
});
</script>

<template>
  <div>
    <div v-if="isLoading" class="flex justify-center items-center py-12">
      <div class="animate-spin rounded-full h-12 w-12 border-b-2 border-blue-600"></div>
    </div>
    <div v-else class="container">
      <div class="flex gap-4 sticky top-safe-top z-10 text-md bg-surface p-4 md:hidden">
        <button
          class="border-b-2 px-2 py-1"
          type="button"
          :class="
            currentTab === DeckBuilderTab.Deck
              ? 'border-2 border-main-color rounded-lg'
              : ''
          "
          @click="clickTab(DeckBuilderTab.Deck)"
        >
          <span>
            Deck {{ deck.getDeckAmount() }} / {{ deck.getDeckMaxAmount() }}
          </span>
        </button>
        <button
          class="border-b-2 px-2 py-1"
          type="button"
          :class="
            currentTab === DeckBuilderTab.Cards
              ? 'border-2 border-main-color rounded-lg'
              : ''
          "
          @click="clickTab(DeckBuilderTab.Cards)"
        >
          Cards
        </button>
        <button
          class="border-b-2 px-2 py-1"
          type="button"
          :class="
            currentTab === DeckBuilderTab.Details
              ? 'border-2 border-main-color rounded-lg'
              : ''
          "
          @click="clickTab(DeckBuilderTab.Details)"
        >
          Details
        </button>
      </div>
      <div class="flex">
        <DeckBuilderDeckTab
          :deck="deck"
          :deck-type-settings="deckTypeSettings"
          :selected-area="selectedArea"
          v-model:name="deck.name"
          :current-tab="currentTab"
          :ignore-passive-filters="ignorePassiveFilters"
          :collection-only-mode="collectionOnlyMode"
          :is-submitting="isSubmitting"
          @submit-form="submitForm"
          @ignore-passive-filters="ignorePassiveFilters = $event"
          @collection-only-mode="collectionOnlyMode = $event"
          @select-card="selectCard"
          @select-slot="selectSlot"
          @convert-deck="convertDeck"
        />
        <DeckBuilderCardsTab
          v-model:current-tab="currentTab"
          :current-area="selectedArea"
          :deck="deck"
          :deck-type-settings="deckTypeSettings"
          @select-card="selectCard"
          :preselect-first-slot="true"
          :ignore-passive-filters="ignorePassiveFilters"
          :collection-only-mode="collectionOnlyMode"
          :filters="filters"
        />
      </div>
    </div>

    <DeckBuilderCardModal
      v-if="selectedCard"
      :selected-card="selectedCard"
      @close="selectedCard = undefined"
    />
  </div>
</template>
