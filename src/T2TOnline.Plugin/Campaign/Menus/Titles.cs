#if HAS_INTEROP
using System;
using System.Text;
using T2TOnline.Core.Campaign;

namespace T2TOnline.Plugin.Campaign.Menus;

/// <summary>
/// The text panel's names for the host's menus: for the panel, in this player's language (<see cref="Panel"/>); for the log, in
/// words, in English (<see cref="Of"/>).
/// </summary>
internal static class Titles
{
    /// <summary>The panel's name for the host's screen <paramref name="state"/> (its variant read from its data); <paramref name="known"/> false for one this game doesn't know.</summary>
    public static PanelWord Panel(MenuState state, out bool known)
    {
        string variant = state.Type switch
        {
            RunStartCapture.OldSquad => state.Data.Whole(RunStartCapture.ModeKey, -1) switch
            {
                RunPreviewSet.SuperStarOnly => MenuPanelText.Superstar,
                RunPreviewSet.FullSequence => MenuPanelText.Draft,
                _ => string.Empty,
            },
            MenuPayloads.Game => state.Data.Text("context"),
            MenuPayloads.RunEnd => RunEndView.Of(state.Data) switch
            {
                RunEndView.Variant.DuringRun => MenuPanelText.DuringRun,
                RunEndView.Variant.History => MenuPanelText.History,
                _ => string.Empty,
            },
            _ => string.Empty,
        };
        return MenuPanelText.Title(state.Type, variant, out known);
    }

    /// <summary>A menu's name for the log.</summary>
    public static string Of(MenuState state) => state.Type switch
    {
        "EventChoiceMenu" => "Event",
        "CanadaCurseMenu" => "Canada curse",
        RunStartCapture.OldSquad => state.Data.Whole(RunStartCapture.ModeKey, -1) switch
        {
            RunPreviewSet.SuperStarOnly => "Superstar pick",
            RunPreviewSet.FullSequence => "Old school draft",
            _ => "Old squad",
        },
        "BenchwarmerMenu" => "Benchwarmers",
        "ControllerAssignmentMenu" => "Controllers",
        "WorldMapMenu" => "Map menu",
        "LineupMenu" => "Lineup",
        MenuPayloads.Game => state.Data.Text("context") switch
        {
            "EndOfPeriod" => "End of period",
            "EndOfGame" => "End of game",
            _ => "Paused",
        },
        MenuPayloads.RunEnd => RunEndView.Of(state.Data) switch
        {
            RunEndView.Variant.DuringRun => "Run stats",
            RunEndView.Variant.History => "Run history",
            _ => "Run summary",
        },
        MenuPayloads.PermanentUnlock => "New unlocks",
        MenuPayloads.RelicReward => "Relic reward",
        MenuPayloads.PowerUpReward => "Power-up reward",
        MenuPayloads.ChooseMeta => "Choose a squad",
        "CustomizableYesNoPrompt" => "Question",
        "CustomizableDismissablePrompt" => "Notice",
        "GameSettingsMenuV2" or "ShootoutGameSettingsMenuV2" => "Match settings",
        "UnlockableMenu" => "Unlocks",
        _ => Words(state.Type.EndsWith("Menu", StringComparison.Ordinal) && state.Type.Length > 4 ? state.Type[..^4] : state.Type),
    };

    /// <summary>A code name in words ("NurseHealAll": "Nurse heal all").</summary>
    public static string Words(string name)
    {
        var words = new StringBuilder(name.Length + 8);
        for (int i = 0; i < name.Length; i++)
        {
            char c = name[i];
            if (i > 0 && char.IsUpper(c) && !char.IsUpper(name[i - 1]))
            {
                words.Append(' ').Append(char.ToLowerInvariant(c));
            }
            else
            {
                words.Append(c == '_' ? ' ' : c);
            }
        }

        return words.ToString();
    }
}
#endif
