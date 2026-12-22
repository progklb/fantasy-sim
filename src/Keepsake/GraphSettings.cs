using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;

namespace Keepsake
{
    /// <summary>
    /// What a graph may contain. Only types from the listed assemblies (and ordinary collections) are ever created, so a save
    /// cannot be used to create anything else.
    /// </summary>
    public sealed class GraphSettings
    {
        private readonly HashSet<Assembly> _assemblies;
        private readonly Dictionary<object, string> _constants = new Dictionary<object, string>(ByReference.Instance);
        private readonly Dictionary<string, object> _constantsByName = new Dictionary<string, object>();
        private readonly HashSet<object> _partsDone = new HashSet<object>(ByReference.Instance);
        private readonly Dictionary<string, string> _renamed = new Dictionary<string, string>();

        /// <summary>
        /// Objects held in static fields of these assemblies count as constants: rules and definitions that belong to the program,
        /// not to the save. They are saved by name.
        /// </summary>
        public GraphSettings(params Assembly[] assemblies)
        {
            _assemblies = new HashSet<Assembly>(assemblies);
            var held = new List<(string Name, object? Value)>();
            foreach (var type in assemblies.SelectMany(a => a.GetTypes()).OrderBy(t => t.FullName, StringComparer.Ordinal))
            {
                if (type.ContainsGenericParameters || type.IsDefined(typeof(CompilerGeneratedAttribute), false)) continue;
                foreach (var f in type.GetFields(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly).OrderBy(f => f.Name, StringComparer.Ordinal))
                    if (!f.IsLiteral && IsObject(f.FieldType)) held.Add((type.FullName + "." + TypeFacts.CleanName(f.Name), f.GetValue(null)));
            }
            // An object with a field of its own goes by that name rather than by its place in some list, which may change.
            foreach (var (name, value) in held) if (IsConstantObject(value) && !(value is Array)) Name(name, value!);
            foreach (var (name, value) in held) AddWithParts(name, value);
        }

        /// <summary>Lets saves made before a type, field or constant was renamed still load. Fields and constants are written "Namespace.Type.field".</summary>
        public GraphSettings Renamed(string before, string now)
        {
            _renamed[before] = now;
            return this;
        }

        internal string NameNow(string name) => _renamed.TryGetValue(name, out var now) ? now : name;
        internal bool IsConstant(object o) => _constants.ContainsKey(o);
        internal bool TryName(object o, out string name) => _constants.TryGetValue(o, out name);
        internal object Constant(string name)
            => _constantsByName.TryGetValue(NameNow(name), out var o) ? o : throw new SaveException($"The save uses {name}, which this version does not have.");

        private static bool IsObject(Type t) => !t.IsValueType && t != typeof(string) && !typeof(Delegate).IsAssignableFrom(t);

        private bool IsConstantObject(object? value)
            => value != null && IsObject(value.GetType()) && (value is Array || _assemblies.Contains(value.GetType().Assembly) || TypeFacts.IsCollection(value.GetType()));

        private void Name(string name, object value)
        {
            if (_constants.ContainsKey(value)) return;
            _constants[value] = name;
            _constantsByName[name] = value;
        }

        /// <summary>Names an object and the objects inside it.</summary>
        private void AddWithParts(string name, object? value)
        {
            if (!IsConstantObject(value) || !_partsDone.Add(value!)) return;
            Name(name, value!);
            name = _constants[value!];
            var type = value!.GetType();
            if (value is Array array)
            {
                if (IsObject(type.GetElementType()!)) for (int i = 0; i < array.Length; i++) AddWithParts($"{name}[{i}]", array.GetValue(i));
            }
            else if (!TypeFacts.IsCollection(type))
                foreach (var f in TypeFacts.Of(type).Fields) if (IsObject(f.Info.FieldType)) AddWithParts(name + "." + f.Name, f.Info.GetValue(value));
        }

        internal Type? Find(string fullName)
        {
            fullName = NameNow(fullName);
            foreach (var a in _assemblies) if (a.GetType(fullName) is Type t) return t;
            return TypeFacts.Ordinary.TryGetValue(fullName, out var known) ? known : null;
        }

        internal bool Allows(Type t) => _assemblies.Contains(t.Assembly) || TypeFacts.Ordinary.ContainsKey(t.FullName ?? "");

        internal sealed class ByReference : IEqualityComparer<object>
        {
            public static readonly ByReference Instance = new ByReference();
            bool IEqualityComparer<object>.Equals(object? a, object? b) => ReferenceEquals(a, b);
            int IEqualityComparer<object>.GetHashCode(object o) => RuntimeHelpers.GetHashCode(o);
        }
    }
}
