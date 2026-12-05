using HubLogic;

PendingMarkerTests.All();
AppActivityTests.All();

Console.WriteLine($"\n{T.Passed} passed, {T.Failures} failed");
return T.Failures == 0 ? 0 : 1;
