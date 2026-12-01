import { defineStore } from 'pinia'
import type { SiteSettingsApiModel, OverviewSettingsApiModel, DeckTypeSettingsApiModel } from '~/api/default'

const SITE_TTL_MS = 10 * 60 * 1000 // 10 minutes

interface CachedItem<T> {
  data: T
  fetchedAt: number
}

export const useSiteStore = defineStore('site', {
  state: () => ({
    siteSettings: null as CachedItem<SiteSettingsApiModel> | null,
    overviewSettings: null as CachedItem<OverviewSettingsApiModel> | null,
    deckTypeSettings: {} as Record<number, CachedItem<DeckTypeSettingsApiModel>>,
  }),

  getters: {
    isExpired:
      () =>
      <T>(cached: CachedItem<T> | null): boolean =>
        !cached || Date.now() - cached.fetchedAt > SITE_TTL_MS,
  },

  actions: {
    setSiteSettings(data: SiteSettingsApiModel) {
      this.siteSettings = { data, fetchedAt: Date.now() }
    },
    setOverviewSettings(data: OverviewSettingsApiModel) {
      this.overviewSettings = { data, fetchedAt: Date.now() }
    },
    setDeckTypeSettings(typeId: number, data: DeckTypeSettingsApiModel) {
      this.deckTypeSettings[typeId] = { data, fetchedAt: Date.now() }
    },
  },
})
