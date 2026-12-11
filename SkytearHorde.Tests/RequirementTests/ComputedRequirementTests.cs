using Moq;
using SkytearHorde.Entities.Enums;
using SkytearHorde.Entities.Interfaces;
using SkytearHorde.Entities.Models.Business;
using SkytearHorde.Entities.Requirements;
using SkytearHorde.Tests.Utils;

namespace SkytearHorde.Tests.RequirementTests
{
    [TestFixture]
    public class ComputedRequirementTests
    {
        [Test]
        public void IsValid_SumEqual_ReturnsTrue()
        {
            var cards = new[]
            {
                CardTestHelper.CreateCard(1, new Dictionary<string, string[]>
                {
                    { "Attack", new[] { "3" } },
                    { "Defense", new[] { "3" } }
                })
            };

            var config = CreateConfig(
                ComputedType.Sum, "Attack",
                ComputedType.Sum, "Defense",
                ComputedComparisonType.Equal);

            var requirement = new ComputedRequirement(config);
            var result = requirement.IsValid(cards);

            Assert.That(result, Is.True);
        }

        [Test]
        public void IsValid_SumNotEqual_ReturnsFalse()
        {
            var cards = new[]
            {
                CardTestHelper.CreateCard(1, new Dictionary<string, string[]>
                {
                    { "Attack", new[] { "5" } },
                    { "Defense", new[] { "3" } }
                })
            };

            var config = CreateConfig(
                ComputedType.Sum, "Attack",
                ComputedType.Sum, "Defense",
                ComputedComparisonType.Equal);

            var requirement = new ComputedRequirement(config);
            var result = requirement.IsValid(cards);

            Assert.That(result, Is.False);
        }

        [Test]
        public void IsValid_SumHigherThan_ReturnsTrue()
        {
            var cards = new[]
            {
                CardTestHelper.CreateCard(1, new Dictionary<string, string[]>
                {
                    { "Attack", new[] { "5" } },
                    { "Defense", new[] { "3" } }
                })
            };

            var config = CreateConfig(
                ComputedType.Sum, "Attack",
                ComputedType.Sum, "Defense",
                ComputedComparisonType.HigherThan);

            var requirement = new ComputedRequirement(config);
            var result = requirement.IsValid(cards);

            Assert.That(result, Is.True);
        }

        [Test]
        public void IsValid_SumLowerThan_ReturnsTrue()
        {
            var cards = new[]
            {
                CardTestHelper.CreateCard(1, new Dictionary<string, string[]>
                {
                    { "Attack", new[] { "2" } },
                    { "Defense", new[] { "3" } }
                })
            };

            var config = CreateConfig(
                ComputedType.Sum, "Attack",
                ComputedType.Sum, "Defense",
                ComputedComparisonType.LowerThan);

            var requirement = new ComputedRequirement(config);
            var result = requirement.IsValid(cards);

            Assert.That(result, Is.True);
        }

        [Test]
        public void IsValid_NonNumericValue_TreatedAsZero()
        {
            var cards = new[]
            {
                CardTestHelper.CreateCard(1, new Dictionary<string, string[]>
                {
                    { "Attack", new[] { "abc" } },
                    { "Defense", new[] { "0" } }
                })
            };

            var config = CreateConfig(
                ComputedType.Sum, "Attack",
                ComputedType.Sum, "Defense",
                ComputedComparisonType.Equal);

            var requirement = new ComputedRequirement(config);
            var result = requirement.IsValid(cards);

            Assert.That(result, Is.True);
        }

        [Test]
        public void IsValid_NullAttributeValue_TreatedAsZero()
        {
            var cards = new[]
            {
                CardTestHelper.CreateCard(1, new Dictionary<string, string[]>
                {
                    { "Defense", new[] { "0" } }
                })
            };

            var config = CreateConfig(
                ComputedType.Sum, "Attack",
                ComputedType.Sum, "Defense",
                ComputedComparisonType.Equal);

            var requirement = new ComputedRequirement(config);
            var result = requirement.IsValid(cards);

            Assert.That(result, Is.True);
        }

        [Test]
        public void IsValid_CountUsesEachSidesOwnCards()
        {
            var cards = new[]
            {
                CreateUnit(1, "Primary", "7"),
                CreateUnit(2, "Secondary", "4"),
                CreateUnit(3, "Support", "3")
            };

            var config = CreateUnitTypeConfig(ComputedType.Count, ComputedType.Count, ComputedComparisonType.LowerThan);

            var result = new ComputedRequirement(config).IsValid(cards);

            Assert.That(result, Is.True);
        }

        [Test]
        public void IsValid_SquadWithinPrimaryBudget_ReturnsTrue()
        {
            var cards = new[]
            {
                CreateUnit(1, "Primary", "7"),
                CreateUnit(2, "Secondary", "4"),
                CreateUnit(3, "Support", "3")
            };

            var config = CreateUnitTypeConfig(ComputedType.Sum, ComputedType.Sum, ComputedComparisonType.HigherThan);

            var result = new ComputedRequirement(config).IsValid(cards);

            Assert.That(result, Is.True);
        }

        [Test]
        public void IsValid_SquadOverPrimaryBudget_ReturnsFalse()
        {
            var cards = new[]
            {
                CreateUnit(1, "Primary", "7"),
                CreateUnit(2, "Secondary", "5"),
                CreateUnit(3, "Support", "3")
            };

            var config = CreateUnitTypeConfig(ComputedType.Sum, ComputedType.Sum, ComputedComparisonType.HigherThan);

            var result = new ComputedRequirement(config).IsValid(cards);

            Assert.That(result, Is.False);
        }

        [Test]
        public void IsValid_OneSideHasNoMatchingCards_ReturnsTrue()
        {
            var cards = new[]
            {
                CreateUnit(2, "Secondary", "5"),
                CreateUnit(3, "Support", "3")
            };

            var config = CreateUnitTypeConfig(ComputedType.Sum, ComputedType.Sum, ComputedComparisonType.HigherThan);

            var result = new ComputedRequirement(config).IsValid(cards);

            Assert.That(result, Is.True);
        }

        [Test]
        public void IsValid_MissingConditions_MatchAllCards()
        {
            var cards = new[]
            {
                CardTestHelper.CreateCard(1, new Dictionary<string, string[]> { { "Attack", new[] { "5" } } })
            };

            var config = new ComputedRequirementConfig
            {
                FirstAbilityType = ComputedType.Sum,
                FirstAbilityValue = "Attack",
                SecondAbilityType = ComputedType.Count,
                SecondAbilityValue = "Attack",
                Comparison = ComputedComparisonType.HigherThan
            };

            var result = new ComputedRequirement(config).IsValid(cards);

            Assert.That(result, Is.True);
        }

        private static Card CreateUnit(int id, string unitType, string squadPoints)
        {
            return CardTestHelper.CreateCard(id, new Dictionary<string, string[]>
            {
                { "Unit Type", new[] { unitType } },
                { "Squad Points", new[] { squadPoints } }
            });
        }

        private static ComputedRequirementConfig CreateUnitTypeConfig(
            ComputedType firstType,
            ComputedType secondType,
            ComputedComparisonType comparison)
        {
            return new ComputedRequirementConfig
            {
                FirstAbilityRequirement = new EqualValueRequirement("Unit Type", new[] { "Primary" }),
                FirstAbilityType = firstType,
                FirstAbilityValue = "Squad Points",
                SecondAbilityRequirement = new EqualValueRequirement("Unit Type", new[] { "Secondary", "Support" }),
                SecondAbilityType = secondType,
                SecondAbilityValue = "Squad Points",
                Comparison = comparison
            };
        }

        private static ComputedRequirementConfig CreateConfig(
            ComputedType firstType, string firstValue,
            ComputedType secondType, string secondValue,
            ComputedComparisonType comparison)
        {
            var allCardsCondition = new Mock<ISquadRequirement>();
            allCardsCondition.Setup(r => r.IsValid(It.IsAny<Entities.Models.Business.Card[]>()))
                .Returns(true);

            return new ComputedRequirementConfig
            {
                FirstAbilityRequirement = allCardsCondition.Object,
                FirstAbilityType = firstType,
                FirstAbilityValue = firstValue,
                SecondAbilityRequirement = allCardsCondition.Object,
                SecondAbilityType = secondType,
                SecondAbilityValue = secondValue,
                Comparison = comparison
            };
        }
    }
}
