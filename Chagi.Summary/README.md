# Publicerad resultatsummering

Kör efter att resultat- och matchfilerna har lagts till i
chagi-files/chagi/manifest.json:

~~~powershell
dotnet run --project Chagi.Summary/Chagi.Summary.csproj -- D:\work\repos\chagi-files-live-publish\chagi
~~~

Verktyget kontrollerar manifestets checksummor, läser samma resultatparser som
Chagi och Chagi Web, och skriver summary.json med totalt antal tävlingar,
fighters och medaljer. Det registrerar även filens SHA-256 i manifestet.
En upprepad körning utan nya data ändrar inga filer.

chagi-competition-data/scripts/publish-jirugi-live.ps1 kör verktyget
automatiskt när resultat eller matchdata publiceras. Vid manuell uppdatering av
andra tävlingar körs kommandot ovan innan manifest och data skickas till GitHub.
