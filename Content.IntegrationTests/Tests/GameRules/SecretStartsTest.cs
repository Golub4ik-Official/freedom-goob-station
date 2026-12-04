// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Linq;
using Content.Server.GameTicking;
using Content.Shared.GameTicking.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests.GameRules;

[TestFixture]
[Category("GameRuleTests")]
public sealed class SecretStartsTest
{
    /// <summary>
    ///     Tests that when secret is started, all of the game rules it successfully adds are also started.
    /// </summary>
    [Test]
    public async Task TestSecretStarts()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings
        {
            Dirty = true,
            DummyTicker = false,
            InLobby = true,
        });

        var server = pair.Server;
        await server.WaitIdleAsync();
        var protoMan = server.ResolveDependency<IPrototypeManager>();
        var compFact = server.ResolveDependency<IComponentFactory>();
        var gameTicker = server.ResolveDependency<IEntitySystemManager>().GetEntitySystem<GameTicker>();

        // The secret rule only picks presets whose game rules have enough ready players. With no sessions at
        // all no preset can be picked and the secret rule removes itself, so add enough dummy players to
        // satisfy the most demanding game rule.
        var maxMinPlayers = 0;
        await server.WaitAssertion(() =>
        {
            foreach (var rule in protoMan.EnumeratePrototypes<EntityPrototype>())
            {
                if (rule.TryGetComponent<GameRuleComponent>(out var gameRule, compFact)
                    && gameRule.CancelPresetOnTooFewPlayers)
                {
                    maxMinPlayers = Math.Max(maxMinPlayers, gameRule.MinPlayers);
                }
            }
        });

        await server.AddDummySessions(Math.Max(1, maxMinPlayers));
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            gameTicker.ToggleReadyAll(true);
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            // this mimics roundflow:
            // rules added, then round starts
            gameTicker.AddGameRule("Secret");
            gameTicker.StartGamePresetRules();
        });

        // Wait three ticks for any random update loops that might happen
        await server.WaitRunTicks(3);

        await server.WaitAssertion(() =>
        {
            Assert.That(gameTicker.GetAddedGameRules().Count(), Is.GreaterThan(1), $"No additional rules started by secret rule.");

            // End all rules
            gameTicker.ClearGameRules();
        });

        await pair.CleanReturnAsync();
    }
}
