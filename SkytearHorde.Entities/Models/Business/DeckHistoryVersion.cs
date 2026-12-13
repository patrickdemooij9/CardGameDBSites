namespace SkytearHorde.Entities.Models.Business
{
    public record DeckHistoryVersion
    {
        public required string Name { get; init; }
        public string? Description { get; init; }
        public required DateTime CreatedDate { get; init; }
        public required DeckHistoryCard[] Cards { get; init; }
    }
}
