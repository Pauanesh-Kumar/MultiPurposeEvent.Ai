$project = Join-Path $PSScriptRoot '..\tests\MultiPurposeEvent.Tests\MultiPurposeEvent.Tests.csproj'
dotnet test $project --configuration Test @args
exit $LASTEXITCODE
