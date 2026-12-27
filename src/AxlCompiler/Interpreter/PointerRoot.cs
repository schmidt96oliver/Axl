using AxlCompiler.Mir;
using AxlCompiler.Symbols;

namespace AxlCompiler.Interpreter;

public closed record PointerRoot
{
    public abstract object Read();
    public abstract void Store(object value);

    public sealed record Local(Frame Frame, LocalDef Def) : PointerRoot
    {
        /// <inheritdoc />
        public override object Read()
            => Frame.Read(Def);

        /// <inheritdoc />
        public override void Store(object value)
            => Frame.Store(Def, value);

        /// <inheritdoc />
        public override string ToString() => Frame.Formatter.FormatLocalName(Def);
    }

    public sealed record ClassField(ClassValue ClassValue, FieldSymbol Field) : PointerRoot
    {
        /// <inheritdoc />
        public override object Read()
            => ClassValue.Fields[Field];

        /// <inheritdoc />
        public override void Store(object value)
            => ClassValue.Fields[Field] = value;

        /// <inheritdoc />
        public override string ToString() => Field.FullName;
    }
}