# Axl Project

                                       ≽(◕ ᴗ ◕)≼                                      

# Now

* Cleanup
    * Remove ParameterMode on ParameterSymbol: Only magic fun has `OwnedParameters` and the rest is ownership pass.

3. Copy propagation, small version. One block, temps with a single use. Stop if something in between writes the source.
    * Writing c changes c.N, but writing c.N doesn't change c.

4. Borrow pass. copy p becomes borrow p if:
    * In terminators, always! (branch, switchenum)
    * Operator(with ovf) always!
    * type init first non-mut argument (should be call)
    * the parameter is borrowed,
    * no ref in the same call can change p,
    * and, behind a class, the callee doesn't write behind references.

* Array copy in `Array[T].Set` with `@_ArrayIsShared(array)`

* `mut` exclusivity on Mir
    * Compound assignment should probably evaluate left-to-right with a borrow/exclusivity check
    * Can't see every overlap through a class: `F(c.List, c)`
    * currently `F(l, mut l)` sees changes of the second `l` in the first
    * `F(mut c.Value(), c);`
 

* spike subscripts with get, set, modify (experiment how exactly that looks)

* Infer type arguments from expected type

# Questions / Little ones

* LSP weird cycle crash: Exception during binding never resets `_isBinding*` flags and crashes on second access

# Milestones

# Loose Ends

* Mut exclusivity check

* fix: Completion on lhs after `is`
    * Problem: `let a: |` doesnt show `Base`, `if (a is |)` deosnt show `Color`, because they are filtered
    * Even if lookup options sees them, they would not pass speculative binding

* **Struct layout**
    * Drop struct layout check
    * Replace with `Inhabitation check`
    * Implicit boxing at cycles

* **Compound Assign awkwardnesses**
```
var i = 1;

let w = Wrap(10);
w.Item(mut i) += i;
PrintLine("{w.Value}");

var j = 1;
let v = Wrap(10);
v.Item(mut j) += j + 0;
PrintLine("{v.Value}");

class Wrap {
Value: I32;
init;
fun Item(mut n: I32): mut I32 { n = 5; return mut Value; }
}
```
```
fun Bump(mut n: I32): I32 { n += 1; return n; }
fun Show(a: I32, b: Maybe[I32]) { if (b is .Some(let v)) PrintLine("{a} {v}"); }
var i = 1;
Show(i, .Some(Bump(mut i)));
```
```
struct R { X: I32; init; }
fun Bump(mut n: I32): R { n += 1; return R(n); }
fun Show(a: I32, b: I32) { PrintLine("{a} {b}"); }
var i = 1;
Show(i, Bump(mut i).X);
```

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