// SPDX-License-Identifier: MIT

using System;
using System.Linq;
using Content.Server.GameTicking;
using Content.Shared.CCVar;
using Content.Shared.GameTicking.Components;
using Robust.Shared.Configuration;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests.GameRules;

[TestFixture]
[Category("GameRuleTests")]
public sealed class StartEndGameRulesTest
{
    /// <summary>
    ///     Tests that all game rules can be added/started/ended at the same time without exceptions.
    /// </summary>
    [Test]
    public async Task TestAllConcurrent()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings
        {
            Dirty = true,
            DummyTicker = false,
            InLobby = true,
        });
        var server = pair.Server;
        await server.WaitIdleAsync();
        var gameTicker = server.ResolveDependency<IEntitySystemManager>().GetEntitySystem<GameTicker>();
        var cfg = server.ResolveDependency<IConfigurationManager>();
        Assert.That(cfg.GetCVar(CCVars.GridFill), Is.False);

        // Some rules only start with enough ready players (e.g. the secret rule, which otherwise removes
        // itself without picking a preset). Add enough dummy players to satisfy the most demanding rule.
        var maxMinPlayers = 0;
        await server.WaitAssertion(() =>
        {
            var compFact = server.ResolveDependency<IComponentFactory>();
            foreach (var rule in gameTicker.GetAllGameRulePrototypes())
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
            var rules = gameTicker.GetAllGameRulePrototypes().ToList();
            rules.Sort((x, y) => string.Compare(x.ID, y.ID, StringComparison.Ordinal));

            // Start all rules
            foreach (var rule in rules)
            {
                gameTicker.StartGameRule(rule.ID);
            }
        });

        // Wait three ticks for any random update loops that might happen
        await server.WaitRunTicks(3);

        await server.WaitAssertion(() =>
        {
            // End all rules
            gameTicker.ClearGameRules();
            Assert.That(!gameTicker.GetAddedGameRules().Any());
        });

        await pair.CleanReturnAsync();
    }
}