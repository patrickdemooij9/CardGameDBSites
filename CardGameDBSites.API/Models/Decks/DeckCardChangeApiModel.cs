namespace CardGameDBSites.API.Models.Decks
{
    public class DeckCardChangeApiModel
    {
        public int CardId { get; set; }
        public bool IsSideboard { get; set; }
        public int OldAmount { get; set; }
        public int NewAmount { get; set; }
    }
}
