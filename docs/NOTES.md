# Axl Project

                                       ≽(◕ ᴗ ◕)≼                                      

# Now

* With explicity `owned` parameter and move:
    * Maybe, MutList, List and others can drop `T: copy` (probably)

* move, borrow, copy
    * Definite Initialization?
    
* if passes usage into branches
* switch passes usage into arms
* member acces (exlicit and implicit) pass value usage
* subscript passes
* switch subject
    * Binds as borrow, but let pattern needs copy out (own)
    * Can also move out, then let pattern moves out
    * switch for nocopy types
* reference & deref need copy type
* mut return assignment _copies_ out, must be checked (since it cant be used mutably otherwise)

* test: <init> generates `owned` parameters

* **Spots with ValueUsage.Own**
    * Const value
    * Return (expr body + explicit)
    * Var init, assing (!compound assign is borrow)
    * Reference (to be reworked)
    * Range (because its a struct init)
    * Variant init
    * ?? Switch subject

* **Spots with ValueUsage.Borrow**
    * For iterator
    * String interpolation
    * Unary, Binary ops, logic ops
    * Compound assign
    * if, while condition
    * Deref
    * calle + arguments
    * ?? `is PATTERN`


* **NoCopy stash**
    * Add better `CannotUseAfterMove` error instead `VariableUsedBeforeAssignment`
    * Check definite assignment correctness `F(^list, ^list)`, `F(^list, list)` `list = F(^list); Use(list)` must be ok
    * Use `ParameterMode` for `ParameterSymbol`
    * `Sum(h, Bump(mut h));` for `nocopy h` borrows and has wrong eval order
    * LowerArguments, LowerSwitch, IsPattern need a copy
    * Synthetic init: does copy currently. Needs sink parameters probably
    * Remove `IsMut` in favor of `Mode is Mut` test

__ operands either look (borrow), duplicate (copy) or hand over (move) __

* Check type parameter restriction `copy` against explicit and _inferred_ type params :)
* Validator: `copy` must be copyable type; `borrows` never as assign value

* ToString: One deref implicitly?

* Should deref be explicit? (Except for root). To make sharing visible.

**Switches**
```
var s = Maybe[I32].Some(0);
switch (s) {    // s borrows: Only reads the tag
    .Some(let value) => {   // `let value` wants ownership: Copies or `NotCopyable`. Moving out not possible.
        s = .Some(2);
        Print("{value}");   //! 0
    },
    .None => { }
}
```
So it can't borrow twice. let pattern wants Own.
```
switch (^s) {
    .Some(let value) => { ... },
}
_t = move _s                        // ^s is a temporary like any other → it gets a slot
switchenum borrow _t [Some: bb1]
bb1:
   _value = move (_t as Some).0
```
Is the moving out alternative.

subject	      subject place	                 MIR
bare place s  LowerPlace(s), no temporary	switchenum borrow _s, _v = copy (_s as Some).0
^s	          temporary	                    _t = move _s, switchenum borrow _t, _v = move (_t as Some).0
F()	          temporary	                    _t = F(), the rest as above

* **Parameter modes**
    * `borrow` (default), `sink`, `var`

* **`var` returns**
    * Instantly derefed, must be used directrly

* **Struct layout**
    * Drop struct layout check
    * Replace with `Inhabitation check`

* LSP Rename
* Move `String` to use `List[U8]`

# Questions / Little ones

* LSP weird cycle crash: Exception during binding never resets `_isBinding*` flags and crashes on second access

# Loose Ends

* Mut exclusivity check

* fix: Completion on lhs after `is`
    * Problem: `let a: |` doesnt show `Base`, `if (a is |)` deosnt show `Color`, because they are filtered
    * Even if lookup options sees them, they would not pass speculative binding

# Corpus holes

Operators

* [ ] `==` is opt-in: `P(1) == P(1)` on a struct without declared `==` gives `UndefinedOperator`
* [ ] Positive `+=` test with a user-defined `+`
* [ ] Evaluation order of user-defined operators
* [ ] Operator on a generic struct

Refonly structs

* [ ] Generic refonly struct at runtime (only `MutList` uses one)
* [ ] `Box[&Ref]` copy semantics (copying the struct shares the reference)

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

* [ ] 3–5 AoC-shaped programs (e.g. parse numbers into a `MutList`, sort with a generic fun; grid simulation with)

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