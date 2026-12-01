# Axl Project

                                       ≽(◕ ᴗ ◕)≼                                      

# Now

* Infer type arguments should take `BoundArgument`
```
fun First[T](a: T, b: I32): T = a;
let s: String = First(b = 1, a = "x");
```

* ?? Is `@Primitive` even needed, if they can leave away the `init;` ?
  * `BaseLibrary` could check their structure (i.e. no fields; no init)

* named arguments hover/referenced symbol
  * `SemanticModel.ReferencedSymbolForNamedArgument`
  * remove test filter
* named arguments in completion context (unfiltered is good for now)

* refactor: single BoundTypeInit; lowering splits based on type

* CannotInitialize, WrongArgumentCount, AmbiguousCall


# Questions / Little ones

* How to test BaseLib. Test `MutList`, `String`
* If BaseLib has errors: Tests fail with a mapping error (which makes sense)
  * ?? Have _one_ BaseLib test (no errors), have all others skip if so


* ?? What happens `const S: Struct = ...; S.Field = 1; S.MutMethod();`

* Mir: Validator
    * Phase.Monomorphized: Check that everything is concrete. No TypeParams
    * Call with mut return: ref is directly used and never again

* Separate IfStmt and IfExpr in syntax (-> SemanticModel.BoundNodeFor tests)
  * Rule: Might be settled by ";" discard, no ";" => return. Similar to block return values.

* LSP weird cycle crash: Exception during binding never resets `_isBinding*` flags and crashes on second access

* ?? Move infinite instantiation check to monomorphizer

* refactor: Annoation names `@_Intrinsic`, `@_Primitive`. Must be on base lib

# Milestones

**Integer small ones**
    * `1 div 2` and `1 mod 2`. Euclidean, source-declarable. With unchecked intrinsics
    * `div`, `mod` bind between + and *: `1 + 2*3 mod 4` <=> `1 + ((2*3) mod 4)`
    * Int -> Float conversion; Int widening
    * `1 / 2` on I32/I64 returns F32/F64

**Int with overflow intrinsics**
    * Accept, that intrinsics differ. have `add.i32.wrapped` and `add.i32.ovf` side-by-side
    * Mir gets two targets. + is lowered to
    ` _0, _1 = add.i32.ovf % % ; panic_if _1 "Integer overflow"`
    * Options: `panic_if` instruction vs. `branch _1 bb_ovf bb_next`

**Target-typed literals**
    * Interaction with generics?

# Loose Ends

* Mut exclusivity check

* SemanticModel and Scopes:
    * Record (Scope, LookupOptions) from Binder and removed Completion Probe

# Later

* `===` and `=!=` for reference equality

* Miri flat execution + stack trace + @StackTraceHidden
* `@_Transparent` from Swift: strack traces don't go inside; forced inlining; syntax become that of the caller

* Annotations:
    * Are symbols on Base lib; created by the compiler
    * expose `IsValidOnStructOrClass`, `IsValidOnFun`, ...
    * names: `@_Intrinsic`, `@_Primitive`, `@_Transparent`

* LSP: Signature help, rename, different semantic tokens for struct and class, folding ranges

* Default arguments
    * Declaration error for `fun A()` and `fun A(a: I32 = 1)`, because they could match the same arity
* Blocks that yield values
* Tuples 
* Getters: `get Length: I32 = ...`

* Mir Inliner
    * Measure performance for number heavy code before and after!
    * `@Inline`, `@NoInline` + small size threshold

* Mir Analysis
    * Unreachable code analysis
        * Build HashSet for reachable StmtSyntax by walk on MIR. Then walk over syntax tree to report.
    * Read/Write analysis
        * Unused variables
        * 'var' can be 'let'
        * unecessary parameter 'mut' + self
        * unecessary assignment

# Ideas

[Ideas](IDEAS.md)

* refactor: Split (Lex)Token and SyntaxToken
    * Id => .Text
    * StringText => Text Token + StringEscape token; SyntaxFacts.IsEscape/GetEsxcapedText is source of truth
    * NumLiteral => Split into Number + Suffix
    * Lexer emits Token (struct, Kind + Range)
    * Parser translates to SyntaxToken (Kind + Range, with Parent, trivia and whatnot)
* refactor: Rework syntax tree; Trivia to Tokens; Concrete SyntaxNode construction
    * SyntaxToken = SyntaxNode; removed SyntaxElement
    * Put trivia on tokens; Range not nullable!!
    * Put GarbageSyntax as trivia on tokens
    * Parser TryXX returns null, if grammar does not start here. Remove FirstSets that way
    * Remove diagnostics from events
    * construct Tree directly; remove events
    * Take slots in tree constructor