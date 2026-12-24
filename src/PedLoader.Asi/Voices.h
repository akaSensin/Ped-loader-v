#pragma once

#include <string>
#include <vector>

struct VoicePreset
{
    std::string Group;   // PedVoiceGroup name from the game's peds metadata
    std::string Label;   // what the UI shows
};

/// Voice sets taken from the game's own ped metadata (PedVoiceGroup values).
/// Assigning one to a custom ped is what makes it use a matching voice bank
/// instead of whatever the game falls back to.
namespace Voices
{
    const std::vector<VoicePreset>& Male();
    const std::vector<VoicePreset>& Female();

    /// Resolves a group name to a label, falling back to the raw name.
    std::string LabelFor(const std::string& group);

    bool IsKnown(const std::string& group);

    /// Applies the voice to a live ped so it applies immediately, not only after
    /// a respawn.
    void Apply(int ped, const std::string& group);

    /// Speaks one line in the given voice without changing the ped permanently,
    /// so a voice can be tried while scrolling the list.
    void Preview(int ped, const std::string& group);
}
