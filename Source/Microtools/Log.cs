// parents: @.frostline/graph/m-core.xml
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text;
using UnityEngine;
using Verse;

namespace Microtools
{
    /// <summary>
    /// Framework-wide structured logging seam (adapted from FlexVerse M-LOG,
    /// without module markers). Grep-stable line contract:
    /// [MT][frame][Class:Method][LEVEL] event VARIABLES: {k=v, ...}
    /// </summary>
    public static class Log
    {
        /// <summary>
        /// Gates emission of all log messages. Debug builds log by default;
        /// release builds ship silent — logging is developer tooling, not
        /// player output.
        /// </summary>
#if DEBUG
        public static bool Enabled = true;
#else
        public static bool Enabled = false;
#endif

        /// <summary>Logs a milestone event at the INFO level.</summary>
        // Release builds compile the call sites out entirely: the mod never
        // touches any log there. Debug builds keep them and gate on Enabled.
        [Conditional("DEBUG")]
        [MethodImpl(MethodImplOptions.NoInlining)]
        public static void Info(
            string @event,
            params (string key, object value)[] vars
        )
        {
            Emit("INFO", @event, vars);
        }

        /// <summary>Logs a hot-path event at the DEBUG level.</summary>
        // Release builds compile the call sites out entirely: the mod never
        // touches any log there. Debug builds keep them and gate on Enabled.
        [Conditional("DEBUG")]
        [MethodImpl(MethodImplOptions.NoInlining)]
        public static void Debug(
            string @event,
            params (string key, object value)[] vars
        )
        {
            Emit("DEBUG", @event, vars);
        }

        /// <summary>Logs a recoverable problem at the WARNING level.</summary>
        // Release builds compile the call sites out entirely: the mod never
        // touches any log there. Debug builds keep them and gate on Enabled.
        [Conditional("DEBUG")]
        [MethodImpl(MethodImplOptions.NoInlining)]
        public static void Warning(
            string @event,
            params (string key, object value)[] vars
        )
        {
            Emit("WARNING", @event, vars);
        }

        /// <summary>Logs a failure at the ERROR level.</summary>
        // Release builds compile the call sites out entirely: the mod never
        // touches any log there. Debug builds keep them and gate on Enabled.
        [Conditional("DEBUG")]
        [MethodImpl(MethodImplOptions.NoInlining)]
        public static void Error(
            string @event,
            params (string key, object value)[] vars
        )
        {
            Emit("ERROR", @event, vars);
        }

        private static void Emit(
            string level,
            string @event,
            (string key, object value)[] vars
        )
        {
            if (!Enabled)
            {
                return;
            }

            UnityWrite(
                $"[MT][{Time.frameCount}][{GameTick()}][{Origin()}][{level}] {@event} {FormatVars(vars)}");
        }

        private static string GameTick()
        {
            var tm = Current.Game?.tickManager;
            return tm == null ? "-" : tm.TicksGame.ToString();
        }

        private static string FormatVars((string key, object value)[] vars)
        {
            if (vars == null || vars.Length == 0)
            {
                return "VARIABLES: {}";
            }

            var sb = new StringBuilder("VARIABLES: {");
            for (var i = 0; i < vars.Length; i++)
            {
                if (i > 0)
                {
                    sb.Append(", ");
                }

                sb.Append(vars[i].key).Append('=').Append(Format(vars[i].value));
            }

            return sb.Append('}').ToString();
        }

        private static string Format(object value)
        {
            if (value == null)
            {
                return "";
            }

            return value is IFormattable f
                ? f.ToString(null, CultureInfo.InvariantCulture)
                : value.ToString();
        }

        private static string Origin()
        {
            var method = new StackFrame(3, false).GetMethod();
            if (method == null)
            {
                return "?:?";
            }

            var type = method.DeclaringType != null ? method.DeclaringType.Name : "?";
            return $"{type}:{method.Name}";
        }

        private static bool engineStackTracesDisabled;

        /// <summary>
        /// The sink is the engine application log (Player.log in-game), written
        /// by the engine without a message cap — unlike Verse.Log, which stops
        /// logging after StopLoggingAtMessageCount. Engine-attached stack traces
        /// are turned off once per process: they are not part of this contract.
        /// </summary>
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void UnityWrite(string payload)
        {
            if (!engineStackTracesDisabled)
            {
#if DEBUG
                Waylith.Logging.FileLog.CaptureStackTraces = false;
#endif
                engineStackTracesDisabled = true;
            }

            UnityEngine.Debug.Log(payload);
        }
    }
}
