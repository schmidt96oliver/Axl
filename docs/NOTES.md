# Axl Project

                                       ≽(◕ ᴗ ◕)≼                                      

# Now

* Allow int literal -> float

* ?? Expected type and Unary
* ?? Expected type and binary
* ?? Expected type and compound assign

* test: expected type through
  * assign, var init, if expr, number literal, return, expr body, calls, init

* Fix: If BaseLib has errors, tests fail with a mapping error
    * Have _one_ BaseLib test (no errors), have all others skip if so

* Reorganize test corpus with AI

# Questions / Little ones

* How to test BaseLib. Test `MutList`, `String`
  * Assert tests are nice
  * would benefit from stacktraces :)

* ?? What happens `const S: Struct = ...; S.Field = 1; S.MutMethod();`

* Mir: Validator
    * Phase.Monomorphized: Check that everything is concrete. No TypeParams
    * Call with mut return: ref is directly used and never again

* Separate IfStmt and IfExpr in syntax (-> SemanticModel.BoundNodeFor tests)
  * Rule: Might be settled by ";" discard, no ";" => return. Similar to block return values.

* LSP weird cycle crash: Exception during binding never resets `_isBinding*` flags and crashes on second access

* ?? Move infinite instantiation check to monomorphizer

# Milestones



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