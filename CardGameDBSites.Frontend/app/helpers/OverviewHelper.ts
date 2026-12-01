import type {
  OverviewFilterApiModel,
  OverviewFilterOptionApiModel,
  OverviewSortOptionApiModel,
} from "~/api/default";
import { ToRangeFilterClauses } from "./RangeFilterHelper";
import { FormatKeywordValue, ToKeywordFilterClauses } from "./KeywordFilterHelper";
import {
  OverviewFilterType,
  type OverviewFilterItemModel,
  type OverviewFilterModel,
} from "~/components/overviews/OverviewFilterModel";
import type { OverviewSortModel } from "~/components/overviews/OverviewSortModel";
import { useSiteStore } from "~/stores/SiteStore";

export const EXPANSION_FILTER_ALIAS = "Set Name";

export function GetFilterType(isInline?: boolean | null, isRange?: boolean | null) {
  if (isRange) return OverviewFilterType.RANGE;
  return isInline ? OverviewFilterType.INLINE : OverviewFilterType.DROPDOWN;
}

export function GetKeywordAttributes() {
  return useSiteStore().siteSettings?.data.keywordAttributes ?? [];
}

export function ToOverviewFilters(filters: OverviewFilterApiModel[]) {
  return filters.map<OverviewFilterModel>((filter) => {
    const items = ToFilterItems(filter.options ?? []);

    if (filter.isKeywordFilter) {
      return {
        Alias: filter.alias,
        DisplayName: filter.displayName,
        Type: OverviewFilterType.KEYWORD,
        AutoFillValues: filter.autoFillValues,
        Items: items,
        ToFiltersHandler: (values, matchMode) =>
          ToKeywordFilterClauses(values, matchMode, GetKeywordAttributes()),
        FormatValue: (value) => FormatKeywordValue(value, items),
      };
    }

    return {
      Alias: filter.alias,
      DisplayName: filter.displayName,
      Type: GetFilterType(filter.isInline, filter.isRange),
      AutoFillValues: filter.autoFillValues || filter.isRange,
      ToFiltersHandler: filter.isRange
        ? (values) => ToRangeFilterClauses(filter.alias, values)
        : undefined,
      Items: items,
    };
  });
}

export function ToOverviewSortings(sortOptions: OverviewSortOptionApiModel[]) {
  return sortOptions.map<OverviewSortModel>((sort) => ({
    Name: sort.name,
    Value: sort.value,
  }));
}

function ToFilterItems(options: OverviewFilterOptionApiModel[]) {
  return options.map<OverviewFilterItemModel>((option) => ({
    DisplayName: option.displayName,
    Value: option.value,
    IconUrl: option.iconUrl ?? "",
  }));
}
