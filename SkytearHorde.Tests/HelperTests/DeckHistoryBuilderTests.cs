using SkytearHorde.Business.Helpers;
using SkytearHorde.Entities.Models.Business;

namespace SkytearHorde.Tests.HelperTests
{
    [TestFixture]
    public class DeckHistoryBuilderTests
    {
        private static readonly DateTime Start = new(2026, 11, 14);

        [Test]
        public void Build_NoVersions_ReturnsEmpty()
        {
            Assert.That(DeckHistoryBuilder.Build([]), Is.Empty);
        }

        [Test]
        public void Build_FirstVersion_HasNoChangesAndCountsMainDeckOnly()
        {
            var history = DeckHistoryBuilder.Build([
                Version(0, new DeckHistoryCard(1, 3, false), new DeckHistoryCard(2, 2, false), new DeckHistoryCard(3, 1, true))
            ]);

            Assert.That(history, Has.Length.EqualTo(1));
            Assert.That(history[0].VersionNumber, Is.EqualTo(1));
            Assert.That(history[0].CardCount, Is.EqualTo(5));
            Assert.That(history[0].Changes, Is.Empty);
        }

        [Test]
        public void Build_CardsAddedRemovedAndChanged_ReportsEachChange()
        {
            var history = DeckHistoryBuilder.Build([
                Version(0, new DeckHistoryCard(1, 3, false), new DeckHistoryCard(2, 2, false)),
                Version(1, new DeckHistoryCard(1, 2, false), new DeckHistoryCard(3, 1, false))
            ]);

            Assert.That(history[0].Changes, Is.EqualTo(new[]
            {
                new DeckCardChange(1, false, 3, 2),
                new DeckCardChange(2, false, 2, 0),
                new DeckCardChange(3, false, 0, 1)
            }));
        }

        [Test]
        public void Build_ReturnsNewestFirst()
        {
            var history = DeckHistoryBuilder.Build([
                Version(0, new DeckHistoryCard(1, 1, false)),
                Version(1, new DeckHistoryCard(1, 2, false))
            ]);

            Assert.That(history.Select(it => it.VersionNumber), Is.EqualTo(new[] { 2, 1 }));
            Assert.That(history[0].CreatedDate, Is.EqualTo(Start.AddDays(1)));
        }

        [Test]
        public void Build_SameCardInMainDeckAndSideboard_TrackedSeparately()
        {
            var history = DeckHistoryBuilder.Build([
                Version(0, new DeckHistoryCard(1, 2, false)),
                Version(1, new DeckHistoryCard(1, 1, false), new DeckHistoryCard(1, 1, true))
            ]);

            Assert.That(history[0].Changes, Is.EqualTo(new[]
            {
                new DeckCardChange(1, false, 2, 1),
                new DeckCardChange(1, true, 0, 1)
            }));
        }

        [Test]
        public void Build_SameCardInSeveralRows_AmountsAreSummed()
        {
            var history = DeckHistoryBuilder.Build([
                Version(0, new DeckHistoryCard(1, 1, false), new DeckHistoryCard(1, 1, false)),
                Version(1, new DeckHistoryCard(1, 2, false))
            ]);

            Assert.That(history, Has.Length.EqualTo(1));
        }

        [Test]
        public void Build_UnchangedSave_IsSkippedAndNumbersStayContiguous()
        {
            var history = DeckHistoryBuilder.Build([
                Version(0, new DeckHistoryCard(1, 1, false)),
                Version(1, new DeckHistoryCard(1, 1, false)),
                Version(2, new DeckHistoryCard(1, 2, false))
            ]);

            Assert.That(history.Select(it => it.VersionNumber), Is.EqualTo(new[] { 2, 1 }));
            Assert.That(history[0].CreatedDate, Is.EqualTo(Start.AddDays(2)));
        }

        [Test]
        public void Build_OnlyDescriptionChanged_KeptWithoutCardChanges()
        {
            var history = DeckHistoryBuilder.Build([
                Version(0, new DeckHistoryCard(1, 1, false)),
                Version(1, new DeckHistoryCard(1, 1, false)) with { Description = "New description" }
            ]);

            Assert.That(history, Has.Length.EqualTo(2));
            Assert.That(history[0].DescriptionChanged, Is.True);
            Assert.That(history[0].NameChanged, Is.False);
            Assert.That(history[0].Changes, Is.Empty);
        }

        [Test]
        public void Build_NullAndEmptyDescription_AreTheSame()
        {
            var history = DeckHistoryBuilder.Build([
                Version(0, new DeckHistoryCard(1, 1, false)) with { Description = null },
                Version(1, new DeckHistoryCard(1, 1, false)) with { Description = "" }
            ]);

            Assert.That(history, Has.Length.EqualTo(1));
        }

        [Test]
        public void Build_OnlyNameChanged_FlagsRename()
        {
            var history = DeckHistoryBuilder.Build([
                Version(0, new DeckHistoryCard(1, 1, false)),
                Version(1, new DeckHistoryCard(1, 1, false)) with { Name = "Renamed" }
            ]);

            Assert.That(history[0].NameChanged, Is.True);
        }

        private static DeckHistoryVersion Version(int day, params DeckHistoryCard[] cards)
        {
            return new DeckHistoryVersion
            {
                Name = "Deck",
                Description = "Description",
                CreatedDate = Start.AddDays(day),
                Cards = cards
            };
        }
    }
}
