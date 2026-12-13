using SkytearHorde.Entities.Models.Business;

namespace CardGameDBSites.API.Models.Decks
{
    public class DeckHistoryEntryApiModel
    {
        public int VersionNumber { get; set; }
        public DateTime CreatedDate { get; set; }
        public int CardCount { get; set; }
        public bool NameChanged { get; set; }
        public bool DescriptionChanged { get; set; }
        public DeckCardChangeApiModel[] Changes { get; set; }

        public DeckHistoryEntryApiModel(DeckHistoryEntry entry)
        {
            VersionNumber = entry.VersionNumber;
            CreatedDate = DateTime.SpecifyKind(entry.CreatedDate, DateTimeKind.Utc);
            CardCount = entry.CardCount;
            NameChanged = entry.NameChanged;
            DescriptionChanged = entry.DescriptionChanged;
            Changes = [.. entry.Changes.Select(it => new DeckCardChangeApiModel
            {
                CardId = it.CardId,
                IsSideboard = it.IsSideboard,
                OldAmount = it.OldAmount,
                NewAmount = it.NewAmount
            })];
        }
    }
}
