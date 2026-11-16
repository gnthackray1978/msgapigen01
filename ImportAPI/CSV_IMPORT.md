# Import people from CSV

`POST /data/persons/csv?fileName=people.csv` in **API and ImportAPI** accepts a UTF-8 CSV
as the raw request body (`Content-Type: text/csv` or `application/octet-stream`).
Do not wrap the file in JSON or multipart form data. This avoids ASP.NET form
buffering for large files. The endpoint permits up to 1 GiB per request and uses
bounded parsing and 2,000-row SQL bulk-copy batches.

```powershell
curl.exe --fail-with-body -X POST "https://localhost:<port>/data/persons/csv?fileName=people.csv" -H "Content-Type: text/csv" --data-binary "@C:/data/people.csv"
```

The endpoint uses the existing `IAuth.GetUser()` service, as the GED import
handlers do. A negative user ID returns HTTP 401. It does not accept a user ID
from the request. ImportAPI currently has no bearer authentication middleware;
this change preserves the existing identity arrangement rather than introducing
a separate login scheme. Configure that arrangement before exposing the service.

Successful response (HTTP 200):

```json
{ "importId": 123, "rowsImported": 400000 }
```

Each successful upload creates a new, unselected `DNA.TreeImport`, owned by the
current user, and marks `PersonsProcessed`. Use `/ged/select` to select it if
needed. Reuploading creates another import; it does not append, replace, or
deduplicate against previous uploads. This endpoint imports people only; it
does not run GED parsing or generate Relationships, TreeRecord, PersonOrigins,
groups, duplicate analysis, or geocoding records.

Existing diagram builders look up `PersonId` without an `ImportId` filter. They
will need import/tree scoping to select people unambiguously when CSV files reuse
local person IDs across imports or subtrees.

## Schema setup

Before using the endpoint, run these scripts against the target SQL Server:

1. `Mayflower.Core/Data/Sql/20261029_AddFTMPersonViewMetadata.sql`
2. `Mayflower.Core/Data/Sql/20261029_AddFTMPersonViewCmAmount.sql`

They add nullable columns and can be rerun. The application does not apply them
automatically. `CmAmount` is nullable `decimal(12,4)`; it accepts values from zero
through 99999999.9999 with up to four decimal places.

## CSV mapping

Headers are case insensitive and may appear in any order. All headers below
except `CmAmount` are required. Additional headers are ignored. Quote fields
containing commas, quotes, or newlines; escape a quote by doubling it.

| CSV field | Destination / rule |
| --- | --- |
| PersonId | PersonId; positive integer, unique within SubTreeName in this upload |
| Forename | FirstName, maximum 500 characters |
| Surname | Surname, maximum 500 characters |
| FatherId, MotherId | Original parent PersonIds; blank or zero means unknown |
| BirthYear | Both YearStart and YearEnd; blank means zero |
| BirthLocation | Location and LinkedLocations |
| Lat, Long | Lat and Lng; both supplied or both blank; invariant decimal format |
| SubTreeName | SubTreeName and Origin; may be blank, maximum 100 characters |
| CmAmount | Optional nullable decimal |
| Lineage, SegInfo, Source, SubGroup | Corresponding fields, maximum 100 characters each |

`Id` is allocated independently of CSV `PersonId` to avoid collisions between
uploads. `ImportId` and `UserId` are assigned by the server. Blank coordinates
become zero, with `LocationsCached=false`; supplied coordinates set it to true.
Other flags and alternate coordinates default to false/zero, with alternate
location strings empty. Parent references are retained even when the parent is
absent from the file. Values are trimmed. Records are limited to 65,536 characters.

## Validation and large-file hosting

Invalid CSV returns HTTP 400 with an error and a CSV record number (header is 1;
blank lines are skipped). Invalid UTF-8 returns HTTP 400. Duplicate PersonIds in
the same subtree are rejected using the database's collation. Data is staged in
a connection-local temporary table; no permanent import or people are committed
until all validation succeeds. Cancellation or failures before commit discard
the staging data and roll back permanent writes. The final commit briefly takes
exclusive table locks to allocate IDs safely under the legacy MAX(Id) scheme.

The request stays open until import completes. Configure IIS/reverse-proxy body
limits and request/idle timeouts for the expected file size and duration; those
can impose lower limits than the endpoint's 1 GiB allowance. Each SQL bulk batch
and the final publish command have a 600-second timeout. SQL Server tempdb must
have room for the staged file and the transaction log for the final insert.

## Tests

Parser tests run without a database. The integration test opts into a disposable
SQL Server LocalDB database and never reads application database credentials:

```powershell
$env:PLACEAPI_TEST_CSV_LOCALDB = '1'
dotnet test Mayflower.Tests/Mayflower.Tests.csproj --filter "FullyQualifiedName~PersonCsv"
```

It checks multiple batches, concurrent imports, duplicate IDs, and rollback after
validation and SQL failures. It drops its isolated database afterward.
