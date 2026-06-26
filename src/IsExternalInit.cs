// Polyfill required for 'record' + 'init' properties on netstandard2.1
namespace System.Runtime.CompilerServices
{
    internal static class IsExternalInit { }
}
