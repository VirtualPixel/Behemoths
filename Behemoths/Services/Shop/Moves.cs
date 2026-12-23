using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace Behemoths.Services.Shop
{
    /// <summary>
    /// The bosses' own abilities, hung on the game's own monster states. A monster's brain runs one
    /// "StateSomething" method a frame, with a flag that is up on the first one, so every ability
    /// here is one of three things: step in before a state starts, add to a state as it starts, or
    /// ride along while it runs. Only the host runs brains, so only the host gets here.
    /// </summary>
    internal static partial class Moves
    {
        internal sealed class Hook
        {
            /// <summary>Every frame, before the state. True means the ability is driving right now.</summary>
            public Func<MonoBehaviour, BossKit, bool>? Instead;
            /// <summary>First frame, before the state. True means it went somewhere else instead.</summary>
            public Func<MonoBehaviour, BossKit, bool>? Before;
            /// <summary>First frame, after the state set itself up.</summary>
            public Action<MonoBehaviour, BossKit>? Start;
            /// <summary>Every frame, after the state.</summary>
            public Action<MonoBehaviour, BossKit>? During;
        }

        internal static readonly Dictionary<MethodBase, Hook> Hooks = new();

        /// <summary>The ones whose first-frame flag is called stateStart instead of stateImpulse.</summary>
        internal static readonly List<MethodBase> OnImpulse = new();
        internal static readonly List<MethodBase> OnStart = new();

        static Moves()
        {
            Chasers();
            Throwers();
            Callers();
            Grabbers();
            Gnomes();
            Clown();
        }

        private static Hook At<T>(string method)
        {
            MethodBase? target = AccessTools.Method(typeof(T), method);
            if (target == null)
            {
                Plugin.LogAlways($"[Shop] {typeof(T).Name}.{method} is not in this build, that ability does nothing");
                return new Hook();
            }
            if (Hooks.TryGetValue(target, out Hook hook)) return hook;
            (AccessTools.Field(typeof(T), "stateImpulse") != null ? OnImpulse : OnStart).Add(target);
            return Hooks[target] = new Hook();
        }

        private static void Instead<T>(string method, Func<T, BossKit, bool> move) where T : MonoBehaviour =>
            At<T>(method).Instead = (brain, kit) => move((T)brain, kit);

        private static void Before<T>(string method, Func<T, BossKit, bool> move) where T : MonoBehaviour =>
            At<T>(method).Before = (brain, kit) => move((T)brain, kit);

        private static void Start<T>(string method, Action<T, BossKit> move) where T : MonoBehaviour =>
            At<T>(method).Start = (brain, kit) => move((T)brain, kit);

        private static void During<T>(string method, Action<T, BossKit> move) where T : MonoBehaviour =>
            At<T>(method).During = (brain, kit) => move((T)brain, kit);

        private static BossKit? Ready(MonoBehaviour brain)
        {
            if (!BossRoundService.IsBossLevel || !SemiFunc.IsMasterClientOrSingleplayer()) return null;
            BossKit? kit = BossKit.Of(brain);
            return kit != null && kit.Steps > 0 ? kit : null;
        }

        /// <summary>False when the ability took over and the game's own state should sit this frame out.</summary>
        internal static bool Enter(MethodBase method, MonoBehaviour brain, bool first)
        {
            Hook hook = Hooks[method];
            if (hook.Instead == null && (!first || hook.Before == null)) return true;
            BossKit? kit = Ready(brain);
            if (kit == null) return true;
            if (hook.Instead?.Invoke(brain, kit) == true) return false;
            return !first || hook.Before == null || !hook.Before(brain, kit);
        }

        internal static void Leave(MethodBase method, MonoBehaviour brain, bool started)
        {
            Hook hook = Hooks[method];
            if (hook.During == null && (!started || hook.Start == null)) return;
            BossKit? kit = Ready(brain);
            if (kit == null) return;
            if (started) hook.Start?.Invoke(brain, kit);
            hook.During?.Invoke(brain, kit);
        }

        /// <summary>For everything that isn't a state: who this is, if it bought its ability.</summary>
        internal static BossKit? Owner(MonoBehaviour brain) => Ready(brain);
    }
}
