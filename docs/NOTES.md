# Axl Project

                                       ≽(◕ ᴗ ◕)≼                                      

# Now

* **References**
    * Only on `var` locals. Not `self` or `mut` parameter
    * Put shit on the heap actually. Box them before! They must survive!
        * Prepass over boundtree "ever referenced?"
        * Then replace all `Place.Local` with `Place.Deref`

* **Refonly Structs**
    * Normal structs reject references. Also in type arguments
    * Needs `FrozenBuffer` or similar

* **Remove classes**
    * `TypeInit` -> `StructInit`
    * `IsReferenceType` probably not necessary? -> Use `RefTypeSymbol`
    * Layout check


* **Removing `mut` parameters**
    * How does it reshape exclusivity and call lowering?
    * `list[0] = Grow(list)`
    * `PlaceKind` even needed?
    * What about self?

* **`var` returns**
    * Instantly derefed, must be used directrly 

* TESTS `&` types
  * [ ] `&` MissingTypeArguments
  * [ ] `&` UnappliedPayload
  * [ ] Reference semantics
  * [ ] TypeUsage check for `&` types
  * [ ] Type argument inference through `&`
  * [ ] Take `&` of a generic type

* TESTS refonly struct
  * [ ] Plain type
  * [ ] Plain init


* LSP Rename
* Move `String` to use `List[U8]`

# Questions / Little ones

* LSP weird cycle crash: Exception during binding never resets `_isBinding*` flags and crashes on second access

# Loose Ends

* Mut exclusivity check
* Enums struct layout check

* fix: Completion on lhs after `is`
    * Problem: `let a: |` doesnt show `Base`, `if (a is |)` deosnt show `Color`, because they are filtered
    * Even if lookup options sees them, they would not pass speculative binding

# Corpus holes

Operators

* [ ] `==` is opt-in: `P(1) == P(1)` on a struct/class without declared `==` gives `UndefinedOperator`
* [ ] Positive `+=` test with a user-defined `+`
* [ ] Evaluation order of user-defined operators
* [ ] Operator on a generic struct

Classes

* [ ] Generic class at runtime (only `MutList` uses one)
* [ ] Custom class `init(...)` body
* [ ] Definite-initialization checks in class inits
* [x] Class `self` is read-only (`self = Ref()` inside a class init)
* [ ] Static funs on classes
* [ ] Consts on classes
* [ ] `Box[Ref]` copy semantics (copying the struct shares the reference)

`_` visibility

* [ ] Base's `_` names invisible without `//@internals-visible`: `"x"._utf8` gives `UndefinedMember`
* [ ] Same for `@_BufferNew`: gives `UndefinedName`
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
* [ ] `MutList.RemoveAt`
* [x] `MutList(capacity = n)`
* [ ] `MutList.At` out of bounds
* [ ] `String.Length()` (bytes vs. characters for `"ä"`)
* [ ] `String ==` with different lengths and empty strings
* [ ] `Io.File`: `StdOut.WriteString`
* [ ] `Io.File`: `ReadString` on the empty test StdIn
* [ ] U8 `==`, `ToString`, `Min`/`Max`
* [ ] I64 `div 0` and `mod 0`
* [ ] Printing `inf` and `NaN`
* [ ] `List[T]` and `MutString`

Inits

* [x] A type without `init` can't be constructed (`struct S { X: I32; }` then `S(1)`)
* [ ] Dedicated test for init type-argument inference (`Box(1)`)

Programs

* [ ] 3–5 AoC-shaped programs (e.g. parse numbers into a `MutList`, sort with a generic fun; grid simulation with
  classes)

Smaller gaps

* [ ] Escape sequences beyond `\{ \} \" \\ \n`
* [ ] `Never` as a parameter type
* [ ] Const of a generic `T` type ("rejected for now": which diagnostic?)

# Later

* LSP: Rename (useful!)
* LSP: Signature help
* LSP: folding ranges

* `test "name" { ... }`
* `test Identifier { ... }`
* `test %% { @ExpectPanic("matched sentence") ... }`

* ?? Enums: Offer intrinsic `@_RawValue/Flag/Discriminant`

# Ideas

[Ideas](IDEAS.md)