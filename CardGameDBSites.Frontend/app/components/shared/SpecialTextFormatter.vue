<script setup lang="ts">
import { useSite } from "~/composables/useSite";
import { GetWebpUrl } from "~/helpers/CropUrlHelper";
import { formatAbilityText } from "~/helpers/AbilityTextHelper";

const props = defineProps<{
    content: string
}>();

const siteSettings = await useSite().getSettings();

const formattedText = computed(() => {
    let text = formatAbilityText(props.content);
    siteSettings.keywordImages?.forEach((keywordImage) => {
        const regex = new RegExp(`\\[${keywordImage.keyword}\\]`, 'gi');
        text = text.replace(regex, `<img src="${GetWebpUrl(keywordImage.imageUrl, { width: 16, height: 16 })}" alt="${keywordImage.keyword}" class="inline-block h-4 w-4" />`);
    });
    return text;
});
</script>

<template>
    <span v-html="formattedText"></span>
</template>