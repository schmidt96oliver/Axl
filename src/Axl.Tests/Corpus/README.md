
**Folder names** The feature likely at fault, when the test fails
**Names**
* @check, @build: `<DiagnosticID>[_<Case>]`, except when they have no expected diagnostics
* @run:           `<Construct>_<Behaviour>`

**Conventions**
* `//=` on the line after the `Print` that completes a line
* `<DiagnosticId>_NoCascade` tests that `<DiagnosticId>` is NOT reported and expects different diagnostic
* DO explain the feature, error or bug that is tested, unless obvious
* Use `Fixed:` to explain a bug
* Use `One, Many, EvaluationOrder, <DiagnosticId>_NoCascade, Through<X>, Copied, Evaluated, Ignored, Panics`
* avoid `Weird, Crash, Gap, _1/_2, Can...`