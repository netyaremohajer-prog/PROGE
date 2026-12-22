# PROGE Desktop
Windows WPF desktop application targeting .NET 10. Local JSON persistence under %LocalAppData%\PROGE.

Build from repository root:
`dotnet restore desktop/PROGE.Desktop.csproj`
`dotnet build desktop/PROGE.Desktop.csproj -c Release --no-restore`
`dotnet run --project desktop/PROGE.Desktop.csproj`

This initial native desktop replacement provides applicant CRUD, case notes, queue transitions, local settings, dashboard counts, and launching installed browsers. Booking submission remains operator-confirmed; CAPTCHA and SMS are manual.
