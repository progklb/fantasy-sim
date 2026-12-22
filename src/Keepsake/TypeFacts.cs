using System;
using System.Collections;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;

namespace Keepsake
{
    internal enum Shape : byte { Primitive, Enum, Text, Maybe, Struct, Object, Array, List, Map, Set, Queue, Linked }

    internal sealed class FieldFacts
    {
        public string Name { get; }
        public FieldInfo Info { get; }
        public FieldFacts(string name, FieldInfo info) { Name = name; Info = info; }
    }

    /// <summary>How a type is saved, worked out once.</summary>
    internal sealed class TypeFacts
    {
        private static readonly ConcurrentDictionary<Type, TypeFacts> Known = new ConcurrentDictionary<Type, TypeFacts>();

        /// <summary>System types that may appear in a save.</summary>
        public static readonly Dictionary<string, Type> Ordinary = new[]
        {
            typeof(bool), typeof(byte), typeof(sbyte), typeof(short), typeof(ushort), typeof(int), typeof(uint), typeof(long), typeof(ulong),
            typeof(float), typeof(double), typeof(char), typeof(decimal), typeof(string), typeof(object), typeof(DateTime), typeof(TimeSpan), typeof(Guid),
            typeof(Nullable<>), typeof(KeyValuePair<,>), typeof(List<>), typeof(Dictionary<,>), typeof(HashSet<>), typeof(Queue<>), typeof(LinkedList<>),
            typeof(ValueTuple<>), typeof(ValueTuple<,>), typeof(ValueTuple<,,>), typeof(ValueTuple<,,,>), typeof(ValueTuple<,,,,>),
        }.ToDictionary(t => t.FullName!);

        public Type Type { get; }
        public Shape Shape { get; }
        public TypeCode Code { get; }
        /// <summary>Element types of a collection, or the type inside a Nullable.</summary>
        public Type[] Inner { get; } = Type.EmptyTypes;
        public IReadOnlyList<FieldFacts> Fields { get; } = Array.Empty<FieldFacts>();
        /// <summary>Fields that hold code. They cannot be saved, so whoever creates the object has to fill them.</summary>
        public bool HoldsCode { get; }
        public ConstructorInfo? Constructor { get; }
        public MethodInfo? Adder { get; }
        public MethodInfo? Clearer { get; }

        public static TypeFacts Of(Type t) => Known.GetOrAdd(t, x => new TypeFacts(x));

        public static bool IsCollection(Type t)
        {
            if (!t.IsGenericType) return false;
            var g = t.GetGenericTypeDefinition();
            return g == typeof(List<>) || g == typeof(Dictionary<,>) || g == typeof(HashSet<>) || g == typeof(Queue<>) || g == typeof(LinkedList<>);
        }

        private TypeFacts(Type t)
        {
            Type = t;
            Code = Type.GetTypeCode(t);
            if (t == typeof(string)) { Shape = Shape.Text; return; }
            if (t.IsEnum) { Shape = Shape.Enum; return; }
            if (t.IsPrimitive || t == typeof(decimal)) { Shape = Shape.Primitive; return; }
            if (t.IsArray)
            {
                if (t.GetArrayRank() != 1) throw new SaveException($"{t} cannot be saved: only simple arrays can.");
                Shape = Shape.Array; Inner = new[] { t.GetElementType()! }; return;
            }
            if (t.IsGenericType)
            {
                var g = t.GetGenericTypeDefinition();
                if (g == typeof(Nullable<>)) { Shape = Shape.Maybe; Inner = t.GetGenericArguments(); return; }
                if (IsCollection(t))
                {
                    Shape = g == typeof(List<>) ? Shape.List : g == typeof(Dictionary<,>) ? Shape.Map : g == typeof(HashSet<>) ? Shape.Set : g == typeof(Queue<>) ? Shape.Queue : Shape.Linked;
                    Inner = t.GetGenericArguments();
                    Constructor = t.GetConstructor(Type.EmptyTypes);
                    if (Shape == Shape.Set) Adder = t.GetMethod("Add", Inner);
                    if (Shape == Shape.Queue) Adder = t.GetMethod("Enqueue", Inner);
                    if (Shape == Shape.Linked) Adder = t.GetMethod("AddLast", Inner);
                    if (Shape == Shape.Set || Shape == Shape.Queue || Shape == Shape.Linked) Clearer = t.GetMethod("Clear", Type.EmptyTypes);
                    return;
                }
            }
            Shape = t.IsValueType ? Shape.Struct : Shape.Object;
            const BindingFlags own = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
            var fields = new List<FieldFacts>();
            for (var level = t; level != null && level != typeof(object) && level != typeof(ValueType); level = level.BaseType)
                foreach (var f in level.GetFields(own).OrderBy(f => f.Name, StringComparer.Ordinal))
                {
                    if (HoldsDelegates(f.FieldType)) { HoldsCode = true; continue; }
                    if (f.IsNotSerialized || f.FieldType.IsPointer || typeof(Type).IsAssignableFrom(f.FieldType)) continue;
                    string name = CleanName(f.Name);
                    fields.Add(new FieldFacts(fields.Any(x => x.Name == name) ? name + "@" + level.Name : name, f));
                }
            Fields = fields;
            if (!t.IsAbstract) Constructor = t.GetConstructor(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic, null, Type.EmptyTypes, null);
        }

        private static bool HoldsDelegates(Type t)
            => typeof(Delegate).IsAssignableFrom(t) || t.IsArray && HoldsDelegates(t.GetElementType()!) || IsCollection(t) && t.GetGenericArguments().Any(HoldsDelegates);

        /// <summary>A property's hidden field goes by the property's name.</summary>
        public static string CleanName(string field)
            => field.Length > 1 && field[0] == '<' && field.IndexOf('>') is int end && end > 1 ? field.Substring(1, end - 1) : field;

        /// <summary>Classes that decide for themselves when they are equal cannot be keys: they are not filled in yet when the key is needed.</summary>
        public static bool IsSafeKey(Type t)
            => t.IsValueType || t == typeof(string) || t.GetMethod("GetHashCode", Type.EmptyTypes)!.DeclaringType == typeof(object);
    }
}
