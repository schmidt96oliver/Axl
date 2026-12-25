# Axl Project

                                       ≽(◕ ᴗ ◕)≼                                      

# Now

* Remove Constvalue.Type symbols (can be derived from context)
* Const lists with unfilled array elements => const value?

* TEST: Array copies benchmark
* Benchmark: Add detailed block+instruction for allocations and copies

* Remove `IsMut` in favor of `Mode is Mut` test
* move, borrow, copy: Definite Initialization?



**Spike: value lists** (`spike/valuelist`)

* List types behave like values and copy
* Copy-on-write: A copy marks the `BufferValue` as shared, the first write into a shared buffer copies it
    * Borrows must not mark it. Otherwise even `l.Length()` makes the next `l.Add(..)` copy everything
    * Frozen could be "shared forever"
    * A write into a shared buffer should panic, so that a Base method which forgot to copy fails loudly
* Start with `Get`/`Set` instead of `At`
    * Changing a nested list means get, change, set back, which copies the inner list each time
* Known and ok for now: Borrows leak writes. `F(l, mut l)` sees changes of the second `l` in the first

* **Split `At` by `mut` return**
    * `mut fun At(i: I32): mut T` is picked for assignment, or if there is no non-mut fun
    * `fun At(i: I32): T` is picked for normal access
    * Relaxes "overloads by arity only", but picks by usage and not by type
    * Tricky: `grid.At(0).Add(1)` needs the `mut` one, but that's only known after `Add` is bound
* **Exclusivity check**
    * Should run on MIR, now that there are borrows
    * Compound assignment should probably evaluate left-to-right with a borrow/exclusivity check
    * Can't see every overlap through a class: `F(c.List, c)`
* **`mut` as a parameter mode in MIR** instead of a `RefType`
* **Struct layout**
    * Drop struct layout check
    * Replace with `Inhabitation check`
    * Implicit boxing at cycles

* LSP Rename
* Move `String` to use `List[U8]`

# Questions / Little ones

* LSP weird cycle crash: Exception during binding never resets `_isBinding*` flags and crashes on second access

# Milestones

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

* ?? Enums: Offer intrinsic `@_RawValue/Flag/Discriminant`

# Ideas

[Ideas](IDEAS.md)