namespace SkytearHorde.Entities.Models.Business
{
    public record DeckCardChange(int CardId, bool IsSideboard, int OldAmount, int NewAmount);
}
