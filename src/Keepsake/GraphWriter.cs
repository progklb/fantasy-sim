using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace Keepsake
{
    /// <summary>
    /// Writes an object and everything it refers to: private state, cycles, shared references and all. Fields marked
    /// [NonSerialized] and fields that hold code (delegates and events) are left out.
    /// </summary>
    public sealed class GraphWriter
    {
        private readonly GraphSettings _settings;
        private readonly BinaryWriter _out;
        private readonly Dictionary<object, int> _ids = new Dictionary<object, int>(GraphSettings.ByReference.Instance);
        private readonly Dictionary<string, int> _texts = new Dictionary<string, int>();
        private readonly Dictionary<Type, int> _types = new Dictionary<Type, int>();
        private readonly Queue<object> _waiting = new Queue<object>();

        private GraphWriter(Stream to, GraphSettings settings)
        {
            _settings = settings;
            _out = new BinaryWriter(to, new UTF8Encoding(false), leaveOpen: true);
        }

        public static void Write(Stream to, object root, GraphSettings settings)
        {
            using var buffer = new BufferedStream(new Uncloseable(to), 1 << 16);
            var w = new GraphWriter(buffer, settings);
            w.Reference(root, "");
            // Objects are written one after another rather than inside each other, so deep graphs cannot overflow the stack.
            while (w._waiting.Count > 0) w.Body(w._waiting.Dequeue());
            w._out.Flush();
        }

        private void Number(int n)
        {
            uint v = (uint)n;
            while (v >= 0x80) { _out.Write((byte)(v | 0x80)); v >>= 7; }
            _out.Write((byte)v);
        }

        private void Text(string? s)
        {
            if (s == null) { Number(0); return; }
            if (_texts.TryGetValue(s, out int id)) { Number(id); return; }
            _texts[s] = id = _texts.Count + 1;
            Number(id);
            _out.Write(s);
        }

        private void TypeRef(Type t)
        {
            // A field declared as, say, IReadOnlyList only matters for what it holds.
            if (t.IsInterface && !_settings.Allows(t)) t = typeof(object);
            if (_types.TryGetValue(t, out int id)) { Number(id); return; }
            var facts = TypeFacts.Of(t);
            if (!t.IsArray && !_settings.Allows(t.IsGenericType ? t.GetGenericTypeDefinition() : t)) throw new SaveException($"{t} cannot be saved.");
            _types[t] = id = _types.Count;
            Number(id);
            _out.Write((byte)facts.Shape);
            Text(t.IsArray ? "[]" : (t.IsGenericType ? t.GetGenericTypeDefinition() : t).FullName);
            var parts = t.IsArray ? facts.Inner : t.IsGenericType ? t.GetGenericArguments() : Type.EmptyTypes;
            Number(parts.Length);
            foreach (var p in parts) TypeRef(p);
            if (facts.Shape == Shape.Map && !TypeFacts.IsSafeKey(facts.Inner[0]) || facts.Shape == Shape.Set && !TypeFacts.IsSafeKey(facts.Inner[0]))
                throw new SaveException($"{t} cannot be saved: {facts.Inner[0].Name} compares by value, so it cannot be a key.");
            if (facts.Shape == Shape.Primitive || facts.Shape == Shape.Enum) _out.Write((byte)facts.Code);
            // Field names and types are stored too, so a newer version can still read the save.
            Number(facts.Fields.Count);
            foreach (var f in facts.Fields) { Text(f.Name); TypeRef(f.Info.FieldType); }
        }

        private void Reference(object? o, string where)
        {
            if (o == null) { Number(0); return; }
            if (o is string s) { Number(1); Text("\""); Text(s); return; }
            if (_settings.TryName(o, out var constant)) { Number(1); Text(constant); return; }
            if (_ids.TryGetValue(o, out int id)) { Number(id + 2); return; }
            if (o.GetType().IsValueType) throw new SaveException($"A {o.GetType().Name} held as an object cannot be saved ({where}).");
            _ids[o] = id = _ids.Count;
            Number(id + 2);
            try { TypeRef(o.GetType()); }
            catch (SaveException e) { throw new SaveException($"{e.Message} It was found in {where}.", e); }
            if (o is Array a) Number(a.Length);
            _waiting.Enqueue(o);
        }

        private void Value(TypeFacts type, object? v, string where)
        {
            switch (type.Shape)
            {
                case Shape.Primitive: Primitive(type.Code, v!); break;
                case Shape.Enum: Primitive(type.Code, Convert.ChangeType(v!, type.Code)); break;
                case Shape.Text: Text((string?)v); break;
                case Shape.Maybe:
                    _out.Write(v != null);
                    if (v != null) Value(TypeFacts.Of(type.Inner[0]), v, where);
                    break;
                case Shape.Struct: Fields(type, v!); break;
                default: Reference(v, where); break;
            }
        }

        private void Fields(TypeFacts type, object o)
        {
            foreach (var f in type.Fields) Value(TypeFacts.Of(f.Info.FieldType), f.Info.GetValue(o), type.Type.Name + "." + f.Name);
        }

        private void Body(object o)
        {
            var type = TypeFacts.Of(o.GetType());
            if (type.Shape == Shape.Object) { Fields(type, o); return; }
            string where = "a " + type.Type.Name;
            var first = TypeFacts.Of(type.Inner[0]);
            if (type.Shape == Shape.Array)
            {
                if (o is byte[] bytes) { _out.Write(bytes); return; }
                foreach (var x in (Array)o) Value(first, x, where);
                return;
            }
            if (type.Shape == Shape.Map)
            {
                var second = TypeFacts.Of(type.Inner[1]);
                var map = (IDictionary)o;
                Number(map.Count);
                foreach (DictionaryEntry kv in map) { Value(first, kv.Key, where); Value(second, kv.Value, where); }
                return;
            }
            int n = 0;
            foreach (var _ in (IEnumerable)o) n++;
            Number(n);
            foreach (var x in (IEnumerable)o) Value(first, x, where);
        }

        private void Primitive(TypeCode code, object v)
        {
            switch (code)
            {
                case TypeCode.Boolean: _out.Write((bool)v); break;
                case TypeCode.Byte: _out.Write((byte)v); break;
                case TypeCode.SByte: _out.Write((sbyte)v); break;
                case TypeCode.Int16: _out.Write((short)v); break;
                case TypeCode.UInt16: _out.Write((ushort)v); break;
                case TypeCode.Int32: _out.Write((int)v); break;
                case TypeCode.UInt32: _out.Write((uint)v); break;
                case TypeCode.Int64: _out.Write((long)v); break;
                case TypeCode.UInt64: _out.Write((ulong)v); break;
                case TypeCode.Single: _out.Write((float)v); break;
                case TypeCode.Double: _out.Write((double)v); break;
                case TypeCode.Char: _out.Write((ushort)(char)v); break;
                case TypeCode.Decimal: _out.Write((decimal)v); break;
                default: throw new SaveException($"{v.GetType()} cannot be saved.");
            }
        }

        /// <summary>Lets a buffer be flushed and disposed without closing the stream it writes to.</summary>
        private sealed class Uncloseable : Stream
        {
            private readonly Stream _to;
            public Uncloseable(Stream to) { _to = to; }
            public override bool CanRead => false;
            public override bool CanSeek => false;
            public override bool CanWrite => true;
            public override long Length => throw new NotSupportedException();
            public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
            public override void Flush() => _to.Flush();
            public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
            public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
            public override void SetLength(long value) => throw new NotSupportedException();
            public override void Write(byte[] buffer, int offset, int count) => _to.Write(buffer, offset, count);
        }
    }
}
