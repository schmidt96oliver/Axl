using AxlCompiler.Symbols;

namespace AxlCompiler.Mir.Interpreter;

public closed record PointerRoot
{
    public abstract object Read();
    public abstract void Store(object value);
    public abstract bool IsFrozen { get; }

    public sealed record Local(Frame Frame, Place.Local Place) : PointerRoot
    {
        /// <inheritdoc />
        public override object Read()
            => Frame.Read(Place);

        /// <inheritdoc />
        public override void Store(object value)
            => Frame.Store(Place, value);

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