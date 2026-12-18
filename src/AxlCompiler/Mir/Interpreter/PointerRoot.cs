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

    public sealed record Box(StructValue StructValue) : PointerRoot
    {
        public StructValue StructValue { get; private set; } = StructValue;
        
        /// <inheritdoc />
        public override object Read() => StructValue;

        /// <inheritdoc />
        public override void Store(object value)
        {
            StructValue = (StructValue)value;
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

    public sealed record ClassField(ClassValue ClassValue, FieldSymbol Field) : PointerRoot
    {
        /// <inheritdoc />
        public override object Read()
            => ClassValue.Fields[Field];

        /// <inheritdoc />
        public override void Store(object value)
            => ClassValue.Fields[Field] = value;
        
        public override bool IsFrozen => false;
    }
}