# Axl Project

                                       ≽(◕ ᴗ ◕)≼                                      

# Now

1. Copy + const propagation
    * Minimum: temps with one use, in one block, with a copy or a constant as source. Stop if something in between writes the
    source.
    * Extended: across blocks, then named variables. It's the most interesting algorithm, but I overrated it: only about 3% of
    the remaining instructions in Game of Life are copies or moves at all. Do it for fun, not for the numbers.
    * Think about: writing c changes c.N, but not the other way round. With several uses, replace all or none. And don't
    expect fewer array copies yet.

2. Borrow pass
    * Minimum: terminators, operators, and calls where no ref in the same call can change the place. Leave places behind a
    class as copies. Respect VmCallKind.IsParameterOwned
    * `@_ArrayCopyUck` needs to be exempted from `no ref` or do something else
    * Extended: also borrow behind a class if the callee never writes behind references. Without this, a bag.Items loop keeps
    19 of its 20 copies, so I'd do it right after.
    * Think about: the order must be copy propagation, borrow, OwnershipPass, LastCopyPass. @_ArrayCopyUck is exempt, and the
    validator now watches @_ArraySetUck for you.

3. Two operators in Base (not a pass)
    * !(a < b) does the same with a single comparison.
    * Not for floats: NaN >= 1 must be false, but !(NaN < 1) is true.
    * `List.Get/Set` can to `@_ArrayGetSetUck` and do one check less

* `mut` exclusivity on Mir
    * Can't see every overlap through a class: `F(c.List, c)`
    * `F(mut c.Value(), c);`

# Questions / Little ones

* ?? LastCopy? Moving a field out of a dying local. Make().Items and return b.Items
* Array copy in `Array[T].Set` with `@_ArrayIsShared(array)`
* spike subscripts with get, set, modify (experiment how exactly that looks)
* Infer type arguments from expected type

* LSP weird cycle crash: Exception during binding never resets `_isBinding*` flags and crashes on second access

# Milestones

# Loose Ends

* fix: Completion on lhs after `is`
    * Problem: `let a: |` doesnt show `Base`, `if (a is |)` deosnt show `Color`, because they are filtered
    * Even if lookup options sees them, they would not pass speculative binding

* **Struct layout**
    * Drop struct layout check
    * Replace with `Inhabitation check`
    * Implicit boxing at cycles

# Corpus holes

Operators

* [ ] `==` is opt-in: `P(1) == P(1)` on a struct/class without declared `==` gives `UndefinedOperator`
* [ ] Positive `+=` test with a user-defined `+`
* [ ] Evaluation order of user-defined operators
* [ ] Operator on a generic struct

Classes

* [ ] Generic class at runtime
* [ ] Custom class `init(...)` body
* [ ] Definite-initialization checks in class inits
* [x] Class `self` is read-only (`self = Ref()` inside a class init)
* [ ] Static funs on classes
* [ ] Consts on classes
* [ ] `Box[Ref]` copy semantics (copying the struct shares the reference)

`_` visibility

* [ ] Base's `_` names invisible without `//@internals-visible`: `"x".Utf8` gives `UndefinedMember`
* [ ] Members inherit internal-ness from their owner

Target typing (negative rules)

* [ ] Values never adapt: `let x = 1; let y: I64 = x;`
* [ ] Right-hand side only: `1 + a` with `a: I64` stays an error
* [ ] Right-hand side only: `let x: I64 = 1 + 2` stays an error
* [ ] `-(1)` and `--1` are not target-typed
* [ ] Pin the deferred gap `Set(Box[I64](1), 2)` so it goes red when implemented

Scoping

* [ ] Use before declaration in the same scope
* [ ] Block locals invisible after the block
* [ ] `let b = b;` at top level
* [ ] Is a `for` variable assignable?
* [ ] Priority between a script-declared `F` and a `using`-imported `F`
* [ ] Positive run test: ancestor-namespace members are visible (only the lint is tested)

Loops

* [ ] `break`/`continue` in nested loops (only affects the inner loop)
* [ ] `continue` inside `while`
* [ ] Empty range
* [ ] Reversed range (`for (i in 5..1)`)
* [ ] Plain `while` run test (only Fibonacci today)

BaseLib API with no corpus use

* [ ] `AddWrapped`, `SubWrapped`, `MulWrapped` (I32 and I64)
* [ ] `Unreachable()`
* [ ] `List.RemoveAt`
* [x] `List(capacity = n)`
* [ ] `List.Get/Set` out of bounds
* [ ] `String ==` with different lengths and empty strings
* [ ] `Io.File`: `StdOut.WriteString`
* [ ] `Io.File`: `ReadString` on the empty test StdIn
* [ ] U8 `==`, `ToString`, `Min`/`Max`
* [ ] I64 `div 0` and `mod 0`
* [ ] Printing `inf` and `NaN`

Inits

* [x] A type without `init` can't be constructed (`struct S { X: I32; }` then `S(1)`)
* [ ] Dedicated test for init type-argument inference (`Box(1)`)

Programs

* [ ] 3–5 AoC-shaped programs (e.g. parse numbers into a `List`, sort with a generic fun; grid simulation with
  classes)

Smaller gaps

* [ ] Escape sequences beyond `\{ \} \" \\ \n`
* [ ] `Never` as a parameter type
* [ ] Const of a generic `T` type ("rejected for now": which diagnostic?)

# Later

* LSP: Rename (useful!)
* LSP: Signature help
* LSP: folding ranges

* ?? Enums: Offer intrinsic `@_RawValue/Flag/Discriminant`

# Ideas

[Ideas](IDEAS.md)