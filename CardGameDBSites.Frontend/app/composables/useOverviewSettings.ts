import { ToOverviewFilters, ToOverviewSortings } from "~/helpers/OverviewHelper";

export async function useOverviewSettings() {
  const settings = await useSite().getOverviewSettings();
  return {
    filters: ToOverviewFilters(settings?.filters ?? []),
    sortings: ToOverviewSortings(settings?.sortOptions ?? []),
  };
}
