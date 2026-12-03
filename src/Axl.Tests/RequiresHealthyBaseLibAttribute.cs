using System.Reflection;
using Xunit.v3;

namespace Axl.Tests;

public sealed class RequiresHealthyBaseLibAttribute : BeforeAfterTestAttribute
{
    public override void Before(MethodInfo method, IXunitTest test)
    {
        Assert.SkipWhen(BaseLibHealth.HasErrors, "BaseLib has errors");
    }
}