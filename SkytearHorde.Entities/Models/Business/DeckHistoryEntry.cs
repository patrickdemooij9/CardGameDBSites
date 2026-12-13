namespace SkytearHorde.Entities.Models.Business
{
    public class DeckHistoryEntry
    {
        public required int VersionNumber { get; init; }
        public required DateTime CreatedDate { get; init; }
        public required int CardCount { get; init; }
        public bool NameChanged { get; init; }
        public bool DescriptionChanged { get; init; }
        public required DeckCardChange[] Changes { get; init; }
    }
}
