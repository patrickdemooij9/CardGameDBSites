namespace CardGameDBSites.API.Models.Settings
{
    public class OverviewSettingsApiModel
    {
        public OverviewFilterApiModel[] Filters { get; set; } = [];
        public OverviewSortOptionApiModel[] SortOptions { get; set; } = [];
    }
}
