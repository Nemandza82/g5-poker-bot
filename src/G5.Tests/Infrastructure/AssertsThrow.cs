using System;
using System.Diagnostics;
using System.Runtime.CompilerServices;

namespace G5.Tests.Infrastructure
{
    /// <summary>
    /// G5.Logic uses Debug.Assert extensively. In a Debug build on .NET, a failed Debug.Assert with no
    /// debugger attached calls Environment.FailFast and kills the whole test host. Routing asserts
    /// through a throwing trace listener turns them into ordinary test failures instead.
    /// </summary>
    internal static class AssertsThrow
    {
        [ModuleInitializer]
        internal static void Install()
        {
            Trace.Listeners.Clear();
            Trace.Listeners.Add(new ThrowingTraceListener());
        }
    }

    public sealed class DebugAssertFailedException : Exception
    {
        public DebugAssertFailedException(string? message) : base(message) { }
    }

    internal sealed class ThrowingTraceListener : TraceListener
    {
        public override void Fail(string? message, string? detailMessage) =>
            throw new DebugAssertFailedException($"Debug.Assert failed: {message} {detailMessage}".Trim());

        public override void Fail(string? message) => Fail(message, null);

        public override void Write(string? message) { }

        public override void WriteLine(string? message) { }
    }
}
