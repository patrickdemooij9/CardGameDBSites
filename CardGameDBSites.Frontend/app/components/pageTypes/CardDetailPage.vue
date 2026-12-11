<script setup lang="ts">
import type { CardDetailContentModel } from '~/api/umbraco';
import CardDetailAbility from '../cards/CardDetailAbility.vue';
import PriceHistoryChart from '../cards/PriceHistoryChart.vue';
import CmsImage from '../shared/CmsImage.vue';
import { useCards } from '~/composables/useCards';
import { useSite } from '~/composables/useSite';
import type { CommentViewModel } from '~/api/default';
import CommentSection from '../comments/CommentSection.vue';
import MetaService from '~/services/MetaService';
import { buildBreadcrumbSchema, buildWebPageSchema, toAbsoluteUrl } from '~/helpers/StructuredDataHelper';
import { NormalizePath } from '~/composables/useCardFilterLandings';

const props = defineProps<{
  content: CardDetailContentModel;
}>();

const card = await useCards().loadCardById(props.content.id!);

const requestUrl = useRequestURL();
if (card.urlSegment && NormalizePath(decodeURI(requestUrl.pathname)) !== NormalizePath(card.urlSegment)) {
  await navigateTo(card.urlSegment, { redirectCode: 301, replace: true });
}

const siteSettings = await useSite().getSettings();
const pageUrl = `${requestUrl.origin}${requestUrl.pathname}`;
const cardImageUrl = toAbsoluteUrl(card.imageUrl?.url, requestUrl.origin);
useJsonLd([
  buildWebPageSchema(pageUrl, card.displayName, cardImageUrl
    ? { primaryImageOfPage: { "@type": "ImageObject", url: cardImageUrl } }
    : {}),
  buildBreadcrumbSchema(requestUrl.origin, requestUrl.pathname, card.displayName),
]);
const comments = ref<CommentViewModel[]>(await useComments().loadCommentsByCardId(card.baseId!));

// Leader cards have a meta page; link to it when one exists.
const { data: metaUrl } = await useAsyncData(
  `card-meta-url:${card.baseId}`,
  () =>
    card.baseId != null
      ? new MetaService().getCardMetaUrl(card.baseId).catch(() => null)
      : Promise.resolve(null),
  { default: () => null as string | null }
);

function handleCommentAdded(comment: string) {
  useComments()
    .saveCommentByCardId(card.baseId!, comment)
    .then((loadedComment) => {
      comments.value.push(loadedComment);
    });
}

function handleCommentDeleted(comment: CommentViewModel) {
  comments.value = comments.value.filter((c) => c.id !== comment.id);
  useComments().deleteCardComment(comment.id);
}
</script>

<template>
    <div class="pt-8">
      <div class="container px-4 md:px-8 mb-8">
        <div class="flex flex-col sm:flex-row gap-8">
          <div class="flex flex-col gap-4 shrink-0">
            <div>
              <CmsImage v-if="card.imageUrl" class="sm:h-80" :src="card.imageUrl" :alt="card.displayName" />
            </div>

            <div v-if="card.backImageUrl">
              <CmsImage class="sm:h-80" :src="card.backImageUrl" :alt="card.displayName" />
            </div>
          </div>
          <div class="w-full">
            <div v-if="metaUrl" class="bg-yellow-100 dark:bg-yellow-500/20 rounded mb-4">
              <div class="p-4 flex flex-wrap items-center justify-between gap-2">
                <p class="mb-0">See the competitive meta for {{ card.displayName }}: usage, winrate and the best decks.</p>
                <NuxtLink
                  :href="metaUrl"
                  class="no-underline inline-block bg-gray-900 text-white dark:text-neutral-900 hover:bg-gray-700 font-semibold px-4 py-2 rounded transition-colors"
                >
                  View meta
                </NuxtLink>
              </div>
            </div>

            <div class="bg-surface rounded">
              <div class="p-4">
                <h1 class="text-lg">{{ card.displayName }}</h1>
                <div v-for="(element, index) in siteSettings.cardSections" :key="index" class="mb-2">
                  <div v-if="!element.isDivider">
                    <CardDetailAbility :section="element" :card="card" />
                  </div>
                  <hr v-else="index !== displayItems.length - 1" class="mb-2" />
                </div>
              </div>
            </div>
  
            <!--<div v-if="card.faqLink" class="bg-green-300 rounded mt-8">
              <div class="p-4">
                <p class="mb-2">Looking for frequently asked questions about {{ card.displayName }}?</p>
                <a class="btn btn-outline" :href="card.faqLink" target="_blank">Frequently asked questions</a>
              </div>
            </div>-->

            <div class="bg-surface rounded mt-8">
              <div class="p-4">
                <CommentSection :comments="comments" @add-comment="handleCommentAdded" @delete-comment="handleCommentDeleted" />
              </div>
            </div>

            <PriceHistoryChart v-if="siteSettings.showPrices && card.baseId" :card-id="card.baseId" :variant-id="card.variantId" />
  
            <!--<div v-if="faqItems.length > 0" class="bg-surface rounded mt-8">
              <div class="p-4">
                <h2 class="text-lg">Frequently asked questions</h2>
                <p>These answers are taken from official FAQ or responses from the discord.</p>
                <div v-for="(item, index) in faqItems" :key="index" class="row faq-item">
                  <div class="col-12">
                    <p><b>Question: </b>{{ item.question }}</p>
                    <p><b>Answer: </b>{{ item.answer }}</p>
                  </div>
                </div>
              </div>
            </div>-->
          </div>
        </div>
      </div>
  
      <!--<div v-if="sections.length > 0">
        <div v-for="(cardSection, index) in sections" :key="index" class="container mb-8 px-4 md:px-8">
          <div class="row justify-center">
            <div class="col-12">
              <h2>{{ cardSection.title }}</h2>
            </div>
          </div>
          <div class="row">
            <div v-for="(image, imgIndex) in cardSection.images" :key="imgIndex" class="col-12 col-md-6">
              <img :src="image.url" />
            </div>
          </div>
        </div>
      </div>-->
    </div>
  </template>
  