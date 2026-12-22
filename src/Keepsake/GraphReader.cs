using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text;

namespace Keepsake
{
    /// <summary>
    /// Reads what <see cref="GraphWriter"/> wrote. It can fill an object that already exists: whatever that object already
    /// refers to is kept and filled in turn, so systems that were wired together by their constructors stay wired together.
    /// It reads no further than the end of the graph, so several can follow each other in one stream.
    /// Fields that did not exist when the save was made keep their starting values, and fields that no longer exist are skipped.
    /// </summary>
    public sealed class GraphReader
    {
        private sealed class SavedType
        {
            public Shape Shape;
            public string Name = "";
            public TypeCode Code;
            public SavedType[] Parts = Array.Empty<SavedType>();
            public SavedType[] FieldTypes = Array.Empty<SavedType>();
            public FieldFacts?[] Fields = Array.Empty<FieldFacts?>();
            /// <summary>Fields that were added since the save was made.</summary>
            public FieldFacts[] New = Array.Empty<FieldFacts>();
            /// <summary>The type today, or null if it no longer exists.</summary>
            public TypeFacts? Now;
        }

        private sealed class Unknown { public static readonly Unknown Value = new Unknown(); }

        private static readonly MethodInfo EmptyArray = typeof(Array).GetMethod(nameof(Array.Empty))!;

        private readonly GraphSettings _settings;
        private readonly BinaryReader _in;
        private readonly List<object> _objects = new List<object>();
        private readonly HashSet<object> _reused = new HashSet<object>(GraphSettings.ByReference.Instance);
        private readonly List<string> _texts = new List<string> { "" };
        private readonly List<SavedType> _types = new List<SavedType>();
        private readonly Queue<(SavedType Type, object Target, int Length)> _waiting = new Queue<(SavedType, object, int)>();

        private GraphReader(Stream from, GraphSettings settings)
        {
            _settings = settings;
            _in = new BinaryReader(from, new UTF8Encoding(false), leaveOpen: true);
        }

        /// <summary>Reads a graph and returns its root.</summary>
        public static T Read<T>(Stream from, GraphSettings settings) where T : class => (T)Read(from, settings, null);

        /// <summary>Reads a graph into an existing object of the same type as the one saved.</summary>
        public static void Fill(Stream from, object root, GraphSettings settings)
        {
            if (!ReferenceEquals(Read(from, settings, root), root)) throw new SaveException($"The save does not hold a {root.GetType().Name}.");
        }

        private static object Read(Stream from, GraphSettings settings, object? root)
        {
            var r = new GraphReader(from, settings);
            try
            {
                var result = r.Reference(root) ?? throw new SaveException("The save is empty.");
                while (r._waiting.Count > 0) { var (type, target, length) = r._waiting.Dequeue(); r.Body(type, target, length); }
                return result;
            }
            catch (Exception e) when (e is EndOfStreamException || e is InvalidDataException || e is ArgumentException || e is InvalidCastException || e is IndexOutOfRangeException)
            {
                throw new SaveException("The save could not be understood.", e);
            }
        }

        private int Number()
        {
            uint v = 0;
            for (int shift = 0; shift < 35; shift += 7)
            {
                byte b = _in.ReadByte();
                v |= (uint)(b & 0x7F) << shift;
                if (b < 0x80) return (int)v;
            }
            throw new InvalidDataException();
        }

        private string? Text()
        {
            int id = Number();
            if (id == 0) return null;
            if (id == _texts.Count) _texts.Add(_in.ReadString());
            return _texts[id];
        }

        private SavedType TypeRef()
        {
            int id = Number();
            if (id < _types.Count) return _types[id];
            var t = new SavedType();
            _types.Add(t);
            t.Shape = (Shape)_in.ReadByte();
            t.Name = Text()!;
            t.Parts = new SavedType[Number()];
            for (int i = 0; i < t.Parts.Length; i++) t.Parts[i] = TypeRef();
            if (t.Shape == Shape.Primitive || t.Shape == Shape.Enum) t.Code = (TypeCode)_in.ReadByte();
            t.Now = Resolve(t);
            int fields = Number();
            t.Fields = new FieldFacts?[fields];
            t.FieldTypes = new SavedType[fields];
            for (int i = 0; i < fields; i++)
            {
                string before = _settings.NameNow(t.Name) + "." + Text(), now = _settings.NameNow(before);
                if (now == before) now = _settings.NameNow(t.Name + before.Substring(_settings.NameNow(t.Name).Length));
                string name = now.Substring(now.LastIndexOf('.') + 1);
                t.FieldTypes[i] = TypeRef();
                t.Fields[i] = t.Now?.Fields.FirstOrDefault(f => f.Name == name);
            }
            if (t.Now != null) t.New = t.Now.Fields.Where(f => !t.Fields.Contains(f)).ToArray();
            return t;
        }

        private TypeFacts? Resolve(SavedType t)
        {
            if (t.Parts.Any(p => p.Now == null)) return null;
            var parts = t.Parts.Select(p => p.Now!.Type).ToArray();
            if (t.Name == "[]") return TypeFacts.Of(parts[0].MakeArrayType());
            var type = _settings.Find(t.Name);
            if (type == null) return null;
            if (type.IsGenericTypeDefinition) type = type.MakeGenericType(parts);
            // An interface or base class is only ever the type of a field, so its shape does not matter.
            var facts = TypeFacts.Of(type);
            return facts.Shape == t.Shape ? facts : null;
        }

        private object? Reference(object? existing)
        {
            int id = Number();
            if (id == 0) return null;
            if (id == 1)
            {
                string name = Text()!;
                return name == "\"" ? Text() : _settings.Constant(name);
            }
            id -= 2;
            if (id < _objects.Count) return _objects[id];
            var type = TypeRef();
            int length = type.Shape == Shape.Array ? Number() : 0;
            object o = type.Now == null ? Unknown.Value : CanReuse(existing, type.Now, length) ? existing! : Create(type.Now, length);
            if (type.Now != null) _reused.Add(o);
            _objects.Add(o);
            _waiting.Enqueue((type, o, length));
            return o;
        }

        private bool CanReuse(object? existing, TypeFacts type, int length)
            => existing != null && existing.GetType() == type.Type && !(existing is Array a && (length == 0 || a.Length != length))
               && !_reused.Contains(existing) && !_settings.IsConstant(existing);

        private static object Create(TypeFacts type, int length)
        {
            // Programs share one empty array per type, so a loaded graph should too.
            if (type.Shape == Shape.Array && length == 0) return EmptyArray.MakeGenericMethod(type.Inner[0]).Invoke(null, null)!;
            if (type.Shape == Shape.Array) return Array.CreateInstance(type.Inner[0], length);
            if (type.Constructor != null) return type.Constructor.Invoke(null);
            if (type.HoldsCode) throw new SaveException($"{type.Type.Name} holds code, so it needs a constructor without parameters to be loaded.");
            return RuntimeHelpers.GetUninitializedObject(type.Type);
        }

        /// <summary>Reads a value. If its type is gone, it is read past and <see cref="Unknown"/> is returned.</summary>
        private object? Value(SavedType type, object? existing)
        {
            switch (type.Shape)
            {
                case Shape.Primitive: return Primitive(type.Code);
                case Shape.Enum:
                    var number = Primitive(type.Code);
                    return type.Now == null ? Unknown.Value : Enum.ToObject(type.Now.Type, number);
                case Shape.Text: return Text();
                case Shape.Maybe: return _in.ReadBoolean() ? Value(type.Parts[0], null) : null;
                case Shape.Struct:
                    object box = type.Now == null ? Unknown.Value : Activator.CreateInstance(type.Now.Type)!;
                    Fields(type, box);
                    return box;
                default: return Reference(existing);
            }
        }

        private void Fields(SavedType type, object target)
        {
            for (int i = 0; i < type.Fields.Length; i++)
            {
                var field = target is Unknown ? null : type.Fields[i];
                bool isObject = type.FieldTypes[i].Shape >= Shape.Object;
                var value = Value(type.FieldTypes[i], field != null && isObject ? field.Info.GetValue(target) : null);
                if (field == null || value is Unknown) continue;
                var wanted = field.Info.FieldType;
                if (value == null ? wanted.IsValueType && Nullable.GetUnderlyingType(wanted) == null : !wanted.IsInstanceOfType(value))
                {
                    // An int that has become a long or a float is still the same number.
                    if (value is IConvertible && wanted.IsPrimitive && value.GetType().IsPrimitive) value = Convert.ChangeType(value, wanted);
                    else continue;
                }
                field.Info.SetValue(target, value);
            }
        }

        private void Body(SavedType type, object target, int length)
        {
            if (type.Shape == Shape.Object)
            {
                Fields(type, target);
                // An object made without its constructor would otherwise be missing its newer parts altogether.
                if (type.Now != null)
                    foreach (var f in type.New)
                        if (TypeFacts.Of(f.Info.FieldType).Constructor is ConstructorInfo make && f.Info.GetValue(target) == null) f.Info.SetValue(target, make.Invoke(null));
                return;
            }
            var first = type.Parts[0];
            if (type.Shape == Shape.Array)
            {
                if (first.Shape == Shape.Primitive && first.Code == TypeCode.Byte)
                {
                    var bytes = _in.ReadBytes(length);
                    if (bytes.Length != length) throw new EndOfStreamException();
                    if (target is byte[] to) bytes.CopyTo(to, 0);
                    return;
                }
                var array = target as Array;
                for (int i = 0; i < length; i++)
                {
                    var x = Value(first, first.Shape >= Shape.Object ? array?.GetValue(i) : null);
                    if (!(x is Unknown)) array?.SetValue(x, i);
                }
                return;
            }
            int count = Number();
            if (type.Shape == Shape.Map)
            {
                var map = target as IDictionary;
                map?.Clear();
                for (int i = 0; i < count; i++)
                {
                    var key = Value(first, null);
                    var value = Value(type.Parts[1], null);
                    if (!(key is Unknown) && !(value is Unknown)) map?.Add(key!, value);
                }
                return;
            }
            var list = target as IList;
            if (list != null) list.Clear();
            else type.Now?.Clearer!.Invoke(target, null);
            var argument = new object?[1];
            for (int i = 0; i < count; i++)
            {
                var x = Value(first, null);
                if (x is Unknown || target is Unknown) continue;
                if (list != null) { list.Add(x); continue; }
                argument[0] = x;
                type.Now!.Adder!.Invoke(target, argument);
            }
        }

        private object Primitive(TypeCode code)
        {
            switch (code)
            {
                case TypeCode.Boolean: return _in.ReadBoolean();
                case TypeCode.Byte: return _in.ReadByte();
                case TypeCode.SByte: return _in.ReadSByte();
                case TypeCode.Int16: return _in.ReadInt16();
                case TypeCode.UInt16: return _in.ReadUInt16();
                case TypeCode.Int32: return _in.ReadInt32();
                case TypeCode.UInt32: return _in.ReadUInt32();
                case TypeCode.Int64: return _in.ReadInt64();
                case TypeCode.UInt64: return _in.ReadUInt64();
                case TypeCode.Single: return _in.ReadSingle();
                case TypeCode.Double: return _in.ReadDouble();
                case TypeCode.Char: return (char)_in.ReadUInt16();
                case TypeCode.Decimal: return _in.ReadDecimal();
                default: throw new InvalidDataException();
            }
        }
    }
}
