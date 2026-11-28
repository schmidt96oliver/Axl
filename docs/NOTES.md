# Axl Project

                                       ≽(◕ ᴗ ◕)≼                                      

# Now

===> Definite initialization. Phase 2 (use done insets to calculate at each field)

* Terminator.Successors, .Operands
* refactor: Symbol.VisibleMembers vs .DeclaredMembers; Scope.VisibleSymbols, .DeclaredMembersInScope
            wording "accessible" -> "visible"; Symbol.IsVisibleFrom(compilation), Symbol.MembersVisibleFrom(...)

* What happens to `init() { self = Test(); }` ?

* CannotInitialize, WrongArgumentCount, AmbiguousCall

# Questions / Little ones

* How to test BaseLib. Test `MutList`, `String`

* If BaseLib has errors: Tests fail with a mapping error (which makes sense)
  * ?? Have _one_ BaseLib test (no errors), have all others skip if so

* Mir: Validator
    * Phase.Monomorphized: Check that everything is concrete. No TypeParams
    * Call with mut return: ref is directly used and never again

* Separate IfStmt and IfExpr in syntax (-> SemanticModel.BoundNodeFor tests)

* LSP weird cycle crash: Exception during binding never resets `_isBinding*` flags and crashes on second access

# Milestones

## Target-typed literals

* Interaction with generics?

## Maybe: Struct init

* Transition: Named arguments and receiver type argument inference
* `init` and `_init`. See Claude for details

## Maybe: `@Make(init)`

* Syntax? 
  * `@Make(init) struct AA;` or `struct AA with init { ... }`
  * The latter is more intuitive (write what i want first, then write what should be added)
* See Claude for details.

## Getters: `get Length: I32 = ...`

# Loose Ends

* Mut exclusivity check

* SemanticModel and Scopes:
    * Record (Scope, LookupOptions) from Binder and removed Completion Probe

# Later

* `===` and `=!=` for reference equality

* Miri flat execution + stack trace + @StackTraceHidden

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

* LSP: Signature help, rename, different semantic tokens for struct and class, folding ranges

* A way to require naming arguments at the callsite. Mainly for synthesized inits (which are depended on field order otherwise)
* Default arguments
    * Declaration error for `fun A()` and `fun A(a: I32 = 1)`, because they could match the same arity

* Blocks that yield values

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