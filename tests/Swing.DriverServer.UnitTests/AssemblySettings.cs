using Microsoft.VisualStudio.TestTools.UnitTesting;

// Every live test owns its application, so the tests run side by side. The limit keeps the event threads responsive.
[assembly: Parallelize(Scope = ExecutionScope.MethodLevel, Workers = 6)]
