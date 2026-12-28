using System;

namespace MasterOfPuppets.Movement;

/// <summary>How a formation move arrives. The numbers are saved in the configuration.</summary>
public enum MovementMode {
    /// <summary>Goes past the point without slowing down. Still accepted in macros, to be removed.</summary>
    [Obsolete("Use /moppath to go through several points without stopping, or Precise")]
    Continuous = 0,
    /// <summary>Goes to the exact point and stops.</summary>
    Precise = 1,
    /// <summary>Precise that stops as soon as it is within the precision. Still accepted in macros, to be removed.</summary>
    [Obsolete("Use Precise")]
    Forward = 2,
    /// <summary>Follows the anchor until stopped.</summary>
    Natural = 3,
}
