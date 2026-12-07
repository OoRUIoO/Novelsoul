using System.Runtime.CompilerServices;

// The window checks drive the real windows, so they need the same internal seams the product uses
// (character dialogs, the prompt override, the map editor draft). Checks never ship.
[assembly: InternalsVisibleTo("NovelsoulWindowChecks")]
[assembly: InternalsVisibleTo("NovelsoulChecks")]
