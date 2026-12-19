using AxlCompiler.Symbols;

namespace AxlCompiler.Mir.Interpreter;

public closed record PointerRoot
{
    public abstract object Read();
    public abstract void Store(object value);
    public abstract bool IsFrozen { get; }

    public sealed record Local(Frame Frame, LocalDef Def) : PointerRoot
    {
        /// <inheritdoc />
        public override object Read()
            => Frame.Read(Def);

        /// <inheritdoc />
        public override void Store(object value)
            => Frame.Store(Def, value);

        public override bool IsFrozen => false;
    }

    public sealed record Box(object Value) : PointerRoot
    {
        public object Value { get; private set; } = Value;
        
        /// <inheritdoc />
        public override object Read() => Value;

        /// <inheritdoc />
        public override void Store(object value)
        {
            Value = value;
        }

        /// <inheritdoc />
        public override bool IsFrozen => false;

    }

    public sealed record BufferAt(BufferValue Buffer, int Index) : PointerRoot
    {
        /// <inheritdoc />
        public override object Read()
            => Buffer.ReadOnly[Index] ?? throw new InvalidOperationException($"Buffer uninitialized at {Index}");

        /// <inheritdoc />
        public override void Store(object value)
            => Buffer.Mutable[Index] = value;
        
        
        public override bool IsFrozen => Buffer.IsFrozen;
    }
}