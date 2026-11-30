using System.Runtime.CompilerServices;
using System.Runtime.Versioning;

[assembly: DisableRuntimeMarshalling]

// the MIDI ports are opened through winmm
[assembly: SupportedOSPlatform("windows")]
