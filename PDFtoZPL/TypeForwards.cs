#if NET5_0_OR_GREATER
using System.Runtime.CompilerServices;

// Keep init-only setters compatible with consumers compiled against .NET Standard.
#pragma warning disable RS0016, RS0041 // The forwarded type is owned by the runtime.
[assembly: TypeForwardedTo(typeof(IsExternalInit))]
#pragma warning restore RS0016, RS0041
#endif
