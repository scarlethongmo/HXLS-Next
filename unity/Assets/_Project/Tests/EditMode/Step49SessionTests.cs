using System;
using Hxls.Content;
using Hxls.Player;
using Hxls.Simulation;
using NUnit.Framework;

namespace Hxls.Tests
{
    public sealed class Step49SessionTests
    {
        private static Stage Map() => new Stage(new StageDraft("test:handoff", "Handoff", 3, 3,
            new[] { 0, 1, 2 }, waveSize: 1));

        [TestCase(true)]
        [TestCase(false)]
        public void RetryKeepsOriginAndOriginalPausedFraction(bool catalog)
        {
            using var session = new PlaySession();
            var original = new Battle(Map());
            session.Replace(original, null);
            original.Start();
            session.Active.Advance(.75, () => Assert.Fail());
            original.SetPaused(true);
            session.BeginTrial(Map(), catalog, null);
            var prior = session.Active;
            prior.Bind();
            session.CycleSpeed();
            session.Replace(new Battle(prior.Game.Map), null);
            Assert.IsFalse(prior.Bound);
            Assert.IsTrue(session.InTrial);
            Assert.AreEqual(catalog, session.FromCatalog);
            Assert.AreEqual(2, session.Speed);
            session.ReturnToStudio(null);
            Assert.AreSame(original, session.Active.Game);
            Assert.IsTrue(original.PlayerPaused);
            Assert.IsFalse(session.Active.Bound);
            Assert.IsFalse(session.InTrial);
            Assert.AreEqual(1, session.Speed);
            session.Active.Advance(100, () => Assert.Fail());
            Assert.AreEqual(0, original.Tick);
            original.SetPaused(false);
            session.Active.Advance(.25, () => Assert.Fail());
            Assert.AreEqual(1, original.Tick);
        }

        [Test]
        public void ReplacingRunDetachesDeploymentAndInvalidatesInput()
        {
            using var session = new PlaySession();
            var original = new Battle(Map());
            session.Replace(original, null);
            var old = session.Active;
            old.Bind();
            session.BeginTrial(Map(), true, null);
            Assert.IsFalse(old.Bound);
            Assert.IsTrue(original.ToggleTower(4));
            Assert.IsFalse(old.DeploymentsChanged);
            Assert.IsFalse(session.Active.DeploymentsChanged);
            session.ReturnToStudio(null);
            var restored = session.Active;
            restored.Bind();
            Assert.IsTrue(restored.Bound);
            original.Reset();
            Assert.IsTrue(restored.DeploymentsChanged);
            Assert.IsFalse(restored.Bound);
            Assert.IsFalse(old.DeploymentsChanged);
        }

        [Test]
        public void CommittedFaultConsumesOnlyFinishedStep()
        {
            var game = new Battle(Map());
            using var driver = new BattleDriver(game, 0, null);
            game.Start();
            var error = new InvalidOperationException("spawn observer");
            void Fail(BattleFact fact) => throw error;
            game.FactCommitted += Fail;
            int synced = 0;
            Assert.AreSame(error, Assert.Throws<InvalidOperationException>(() =>
                driver.Advance(2.5, () => synced++)));
            Assert.AreEqual(1, synced);
            Assert.AreEqual(1, game.Tick);
            game.FactCommitted -= Fail;
            driver.Advance(.5, () => Assert.Fail());
            Assert.AreEqual(3, game.Tick);
        }
    }
}
