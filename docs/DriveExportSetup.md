# Export all genealogy imports to Google Drive

MayflowerMewsings now has a **Genealogy exports** section in its control panel. It connects a separate genealogy Google account and asks MSGAPI to upload a new dated CSV and accompanying JSON field guide for each export. All imports owned by the configured website user are included. Existing snapshots and genealogy database records are retained.

The feature is implemented and the first local website export and complete ChatGPT readback have succeeded. The configuration steps below document the setup needed in each environment. The existing ChatGPT Drive connection does not supply credentials to the website.

## 1. Google Cloud setup

The existing website sign-in client was located in the **Georges Trees** Google Cloud project (project ID `georges-trees`), under the OAuth client named **GeorgesTrees**. Use this project for the Drive setup.

The existing website sign-in client was located in `MayflowerMewsings/src/shared/common.js` (both local and live settings):

```text
40002111194-tidi50nrgmsk8vnqokjcvlni7g5lq6j5.apps.googleusercontent.com
```

The user located the matching visible client-ID prefix in **Georges Trees**. **GNTGeoLookups** showed Maps API keys and no OAuth clients. This public value is a client ID, not a client secret.

Setup progress, 1 December 2026: **Google Drive API is enabled** in Georges Trees; the app is **Testing / External**; the genealogy account is a test user. The separate **MayflowerMewsings Drive Export** web client was verified and imported privately. The user's SSMS result confirmed **UserId 1 owns 7,279 people**, and both supplied website sign-in addresses are privately mapped to that owner. The API was rebuilt/restarted, the genealogy export account connected, and the user initiated the first real export. The website reported completion at **21:57:02 Europe/London**. ChatGPT independently retrieved both files from the [MayflowerMewsings Exports folder](https://drive.google.com/drive/folders/11nmN_ttRdQFcYE3yLgTwd-HsAzXOuLga) and parsed the complete CSV: **7,279 rows, 29 columns, 7,279 distinct database IDs, 1,759,345 bytes**. Row/byte counts and schema match the field guide; all rows belong to UserId 1, across imports 2 (20 rows) and 4 (7,259 rows). **Next: a small duplicate-candidate report.** A second dated export, later token refresh, publishing/long-term token lifetime and production hosting remain unverified live.

Both supplied website sign-in addresses are privately mapped to the verified data owner **UserId 1**. The Drive connection is stored per website identity; each login authorizes its genealogy Drive destination on first use.

1. Enable **Google Drive API**.
2. Configure the OAuth consent screen. Add the genealogy account as a test user if the app is in testing. Google testing-mode refresh-token lifetime restrictions may require publishing/configuring the app for ongoing use; follow the Google console's current guidance.
3. Create or configure an OAuth client of type **Web application**. The export client can be separate from the existing website sign-in client. The client secret is used only by MSGAPI.
4. Add the exact redirect URI:

   `http://localhost:5001/exports/drive/connection/callback`

   Add the corresponding HTTPS API URI for production. Do not register the frontend control-panel URL as the OAuth callback. The API redirects back to the control panel after completing the code exchange.

Permissions requested: `openid`, `email`, and `https://www.googleapis.com/auth/drive.file`. The last grants access to files created/selected for this app, including the app-created exports folder. There is no request for access to every file in the account.

## 2. Configure MSGAPI

Use ASP.NET user secrets for development, and the hosting environment's secret/configuration settings for production. Do not commit actual client secrets, refresh credentials, key material or private state. `DriveExport:WebsiteClientId` must be the client ID used by the existing website's Google sign-in, even when the Drive OAuth client differs.

Configuration shape (placeholders must be replaced):

```json
{
  "DriveExport": {
    "WebsiteClientId": "40002111194-tidi50nrgmsk8vnqokjcvlni7g5lq6j5.apps.googleusercontent.com",
    "ClientId": "DRIVE-WEB-OAUTH-CLIENT-ID.apps.googleusercontent.com",
    "ClientSecret": "SET-IN-USER-SECRETS-OR-HOSTING-SECRETS",
    "RedirectUri": "http://localhost:5001/exports/drive/connection/callback",
    "ReturnUri": "http://localhost:1234/controlpanel",
    "ExpectedDriveEmail": "georgegenealogy6@gmail.com",
    "FolderName": "MayflowerMewsings Exports",
    "Owners": [
      {
        "Email": "YOUR-WEBSITE-SIGN-IN-EMAIL",
        "GoogleSubject": "YOUR-WEBSITE-GOOGLE-SUBJECT",
        "UserId": 1
      }
    ]
  }
}
```

`UserId: 1` is an example, **not an inferred ownership mapping**. Verify the actual numeric data owner before configuring it. `Email` is your normal website sign-in account, not the genealogy destination account. `GoogleSubject` is the website account's stable Google `sub` claim; it may be omitted when mapping by verified email, but specifying it is recommended. The export authentication validates the website ID token's audience, verified email and mapping. An unconfigured/unmapped user cannot start an export, access another owner's jobs, or choose a source UserId through the request body.

Read-only SQL to identify current data-owner counts:

```sql
SELECT UserId, COUNT_BIG(*) AS PersonRows
FROM DNA.FTMPersonView
GROUP BY UserId;
```

Example user-secrets commands (replace placeholders locally):

```powershell
dotnet user-secrets set --project Mayflower.API 'DriveExport:WebsiteClientId' '40002111194-tidi50nrgmsk8vnqokjcvlni7g5lq6j5.apps.googleusercontent.com'
dotnet user-secrets set --project Mayflower.API 'DriveExport:ClientId' 'YOUR-DRIVE-OAUTH-CLIENT-ID'
dotnet user-secrets set --project Mayflower.API 'DriveExport:ClientSecret' 'YOUR-DRIVE-OAUTH-CLIENT-SECRET'
dotnet user-secrets set --project Mayflower.API 'DriveExport:RedirectUri' 'http://localhost:5001/exports/drive/connection/callback'
dotnet user-secrets set --project Mayflower.API 'DriveExport:ReturnUri' 'http://localhost:1234/controlpanel'
dotnet user-secrets set --project Mayflower.API 'DriveExport:ExpectedDriveEmail' 'georgegenealogy6@gmail.com'
dotnet user-secrets set --project Mayflower.API 'DriveExport:Owners:0:Email' 'YOUR-WEBSITE-EMAIL'
dotnet user-secrets set --project Mayflower.API 'DriveExport:Owners:0:GoogleSubject' 'YOUR-WEBSITE-GOOGLE-SUBJECT'
dotnet user-secrets set --project Mayflower.API 'DriveExport:Owners:0:UserId' 'YOUR-VERIFIED-DATA-OWNER-ID'
```

Production environment-variable equivalents use double underscores, e.g. `DriveExport__ClientSecret` and `DriveExport__Owners__0__UserId`. Restart MSGAPI after configuration changes. Use production HTTPS callback/return URIs; the only supported plain-HTTP exception is loopback development.

## 3. Private state and hosting

Default private state location: `Mayflower.API/App_Data/DriveExports`. Override with `DriveExport:DataDirectory`, using a persistent folder outside `wwwroot`. It contains a small SQLite job/connection database, protected upload-session/refresh credentials, the Data Protection key ring and temporary snapshot files. It is ignored by Git.

On Windows, Data Protection keys are persisted and encrypted with DPAPI for the hosting identity. Preserve that identity and the key ring across restarts/deployments. On other platforms, configure appropriate encrypted persistent storage and protect the key directory; persisting keys alone does not encrypt them at rest. Removing the key ring requires reconnecting Drive.

Run one API worker per data directory. A process lock prevents two workers using the same state directory simultaneously. This initial implementation is for a single API instance with persistent local storage; use a shared job/credential store before scaling to multiple instances. Persist the directory on hosted deployments and restrict filesystem access to the application identity.

The background worker captures the source owner and destination connection version. Reconnecting/disconnecting does not redirect a queued export to a different account. A changed connection causes that queued export to fail safely; start a new export after reconnecting.

Snapshots are generated by a serializable read transaction, spooled incrementally, then uploaded after the transaction ends. This gives a consistent result and can briefly block concurrent imports; test the expected database workload. Row and byte counts describe the file actually generated. File preparation and upload do not load all people into a browser JSON array.

Network calls use a logger-free HttpClient; full hosting request-URL logs are suppressed to avoid logging OAuth callback codes. Ensure reverse proxies/APM settings also exclude OAuth query strings and credentials. Public API responses never include refresh tokens or upload-session URLs.

## 4. First use

1. Run/rebuild MSGAPI and MayflowerMewsings.
2. Sign into the website with your normal account.
3. In the control panel's **Genealogy exports** section, choose **Connect export Drive**.
4. In Google's window choose `georgegenealogy6@gmail.com` and grant the requested access. The backend rejects a different destination email.
5. The app creates/reuses its own **MayflowerMewsings Exports** folder in that Drive. This is the initial default; selecting an arbitrary existing folder is not part of this implementation.
6. Click **Export to Drive**. The UI polls preparing/uploading status and shows row count, London date/time, **Open in Drive**, and **Field guide** after completion.
7. Each requested export gets a unique timestamped CSV plus `.metadata.json`. The metadata records UTC time, source scope, exact row/byte counts, CSV URL, schema and missing-value conventions. It also explains why duplicate findings are candidates for review.
8. In ChatGPT, use the genealogy Drive connection to open that exact CSV and its field guide. Verify the whole row count before asking for duplicate candidates. Report both database IDs, import/subtree provenance, matching evidence and conflicts. The website export does not itself invoke ChatGPT or merge records.

Interrupted uploads use saved, protected resumable sessions. Completed uploads are reconciled by export ID to avoid creating duplicate snapshots after a lost response. Failed jobs expose a bounded error and allow a new export; completed earlier copies are retained. **Disconnect export Drive** removes the saved local connection, not exported files or website sign-in.

## 5. Validation

Focused tests cover the 50,000-row generator, quoting/newlines, invariant numbers, all-own-import scoping, legacy surnames/date omissions, state expiry/replay, separate account identities, encrypted credential/session storage, idempotent submissions, job ownership, connection changes, restart recovery and resumable Drive responses. Network tests use simulated Google responses.

```powershell
dotnet test Mayflower.Tests/Mayflower.Tests.csproj --filter 'FullyQualifiedName~DriveExportTests|FullyQualifiedName~DriveUploadTests|FullyQualifiedName~ApiEndpointTests'
$env:MSGAPI_TEST_DRIVE_LOCALDB = '1'
dotnet test Mayflower.Tests/Mayflower.Tests.csproj --filter 'FullyQualifiedName~DriveExportSqlTests'
node Mayflower.Tests/DriveExportUiChecks.cjs
```

The SQL integration test creates and drops a disposable LocalDB database and never reads application credentials. If the API locks normal build outputs, use a separate `-p:OutDir=...` temporary test directory. Real Google consent/upload/ChatGPT readback require the configured account; the first local run is verified above. Repeat these checks when configuring another environment.

For local development, choose either an IDE-launched API or a separate background API. Both use port 5001, so stop the background instance before launching/debugging from the IDE. If a background instance is needed, keep it in a separate output directory so it does not lock the IDE's normal `bin/Debug` files. From the MSGAPI repository:

```powershell
$apiRuntimeDirectory = Join-Path $env:TEMP 'MSGAPI-LocalRuntime'
dotnet build Mayflower.API/Mayflower.API.csproj --no-restore "-p:OutDir=$apiRuntimeDirectory\"
dotnet run --project Mayflower.API/Mayflower.API.csproj --no-build --no-restore "-p:OutDir=$apiRuntimeDirectory\" --launch-profile Mayflower.API
```

Stop that API before rebuilding its runtime directory. Normal solution/IDE builds can run while this isolated API remains active; restart/rebuild the isolated copy when you want it to load later code changes. Keep the project working directory and launch profile so development configuration and private Drive state continue to resolve normally.

Build recovery verified on 2 December 2026: the previously launched API was locking `Mayflower.API/bin/Debug/net10.0/Mayflower.Core.dll`, causing MSB3021. Moving it to the temporary runtime directory allowed the normal `dotnet build MSGAPI.sln --no-restore` to pass with zero warnings/errors while that process ran. The website's `npm run build` passed, and both the local API configuration endpoint and control panel returned HTTP 200. The background instance was subsequently stopped after the user encountered a port-5001 conflict when launching from the IDE; zero port-5001 listeners were verified. The user can now start the API from the IDE.

Implementation-session results: 91 selected .NET unit/regression tests and two disposable SQL integration tests passed. The website behaviour script and JSX syntax checks passed; desktop and 375-pixel component previews were inspected with no horizontal overflow. The script uses the neighbouring MayflowerMewsings installation's existing React, jsdom and SWC dependencies and simulated API responses.

First live artifacts: [complete CSV snapshot](https://drive.google.com/file/d/18_MUmg27vQtYheVEntaEAWSA8pRS52QD/view) and [JSON field guide](https://drive.google.com/file/d/1ealMAdbAabclXRAYUpIgstG_8dgLutJV/view). ChatGPT downloaded the original CSV through the connected genealogy Drive tools and parsed all records, rather than relying on a text preview or search result. The original Drive files were unchanged by verification.

## 6. Duplicate CSV preview

The read-only endpoint `POST /exports/drive/duplicates/preview` uses the same website bearer authentication and verified data-owner mapping as export. Its body is:

```json
{
  "fileId": "APP_AUTHORIZED_CSV_FILE_ID",
  "connectionId": "CONNECTION_ID_FROM_GET_EXPORTS_DRIVE_CONNECTION"
}
```

The current sample contract is UTF-8 CSV with exactly these columns, in order:

```csv
ReportType,GroupId,PersonRowId
sample,test-match-1,80998
sample,test-match-1,80999
```

`PersonRowId` means FTMPersonView.Id. The preview reads current person details from the database, scoped to the authenticated data owner. It rejects missing/unowned IDs, duplicate membership, multiple people from one tree, unnamed trees and repeated representatives for the same combination of trees. It returns `readOnly=true`, the source file name/ID, person count, groups and their current person details. The representative year uses the existing maximum member YearStart convention; this endpoint does not generate or verify the best match across the entire dataset.

The preview accepts `ReportType=sample` (up to 2,000 person rows) or `ReportType=complete` (up to 50,000 person rows), with a 10 MiB file limit. Previewing never inserts or deletes DupeEntries. The file must be an uploaded CSV directly in the connected exports folder. The website's **Duplicate suggestions** section provides **Create results CSV**, a link/file-ID input and **Preview duplicate CSV**. A complete report also shows the existing/replacement entry counts and **Replace duplicate list**. Changing the selected file or connection clears stale results. The table displays the first 100 groups while the import covers the entire validated report.

**App-created results files are the chosen workflow:** on 2 December 2026, a live check with MSGAPI's saved connection read its own export (HTTP 200), but could not see the user's manually uploaded sample (Google HTTP 404). ChatGPT's Drive connection could read that sample independently. The user chose to have MSGAPI create the destination file, then let the user or ChatGPT fill it. No broader Drive permissions, browser API key or Google Picker setup are needed for this workflow. Reconnecting with the same scope alone does not grant access to arbitrary manually uploaded files.

`POST /exports/drive/duplicates/results` accepts `{ "connectionId": "CURRENT_CONNECTION_ID", "requestId": "NEW_GUID" }`. It creates a dated CSV containing only the header and returns its observed Drive ID/URL. The earlier `/duplicates/sample` route remains available for sample-named templates. The UI keeps the same request ID when retrying an interrupted creation request. Fill that existing file in place so its app access is retained; do not upload a separate replacement file with a different Drive ID. ChatGPT can replace the raw contents through its Drive tools while preserving the file ID. For manual uploads, use Drive's version-management upload for the existing file rather than creating another file.

**Verified live sample:** [app-created duplicate sample](https://drive.google.com/file/d/1LAgwCt4ogxhyE31fJrC9plMayyrCyp8_/view?usp=drivesdk). MSGAPI created this file; ChatGPT filled it with the user's two verified sample rows while preserving the ID. A live call of the preview service then read the CSV and the current genealogy database, returning one `test-match-1` group, two people (80998 and 80999), ReportType=sample and readOnly=true. The user subsequently verified the signed website flow and supplied a screenshot showing that same group and both records. The original manually uploaded sample remains unchanged, and no duplicate rows were written. Unsigned preview requests return 401. To repeat the website check, paste this app-created file's link under **Duplicate suggestions** and choose **Preview duplicate CSV**.

Validation after adding complete-list replacement: 50 selected sample/preview/import/export/upload/route tests passed, plus three disposable LocalDB integration tests. Both website behaviour scripts and the full website production build passed; desktop and 375-pixel component previews were inspected with no page overflow. The solution build passed with zero warnings/errors using a separate output directory so the user's IDE-launched API remained untouched. Run the checks with:

```powershell
dotnet test Mayflower.Tests/Mayflower.Tests.csproj --filter 'FullyQualifiedName~DuplicateImportTests|FullyQualifiedName~DuplicatePreviewTests|FullyQualifiedName~DriveExportTests|FullyQualifiedName~DriveUploadTests|FullyQualifiedName~ApiEndpointTests'
$env:MSGAPI_TEST_DRIVE_LOCALDB = '1'
dotnet test Mayflower.Tests/Mayflower.Tests.csproj --filter 'FullyQualifiedName~DuplicateImportSqlTests|FullyQualifiedName~DriveExportSqlTests'
node Mayflower.Tests/DuplicatePreviewUiChecks.cjs
node Mayflower.Tests/DriveExportUiChecks.cjs
```

## 7. Import and replace the duplicate list

The user confirmed replacement, one representative per distinct combination of named trees, and choosing the valid match closest to the present. Matching and representative selection happen when producing the report. The importer validates its references and grouping; it does not rerun matching over the entire genealogy database or prove that the report searched every eligible person.

CSV contract v1 retains the exact three columns above. Every person row in a complete report must have `ReportType=complete`. `GroupId` is a report-local label joining the corresponding people; `PersonRowId` is the database row Id. Mixed sample/complete rows, blank files, header-only files, missing IDs, unnamed trees, repeated membership, opposing maternal/paternal groups, and multiple representatives for one tree combination are rejected. `complete` is the report producer's declaration of complete coverage. Keep the source-export reference and matching evidence alongside the report when generating it; these are not additional columns in this version.

For an intentionally complete report with no matches, use the explicit single marker row:

```csv
ReportType,GroupId,PersonRowId
complete,__NO_MATCHES__,
```

This must be the report's only data row. Its preview explicitly states that replacement will clear the user's existing duplicate entries. An empty/truncated CSV does not mean an empty duplicate list.

Workflow:

1. Create the app-owned results CSV, then fill it in place with a genuine complete report. Keep the existing two-row sample marked `sample`; testing the feature does not make a bounded sample complete.
2. Choose **Preview duplicate CSV**. A complete preview reads the current owned person details and existing duplicate-list count, then returns a protected preview token valid for 15 minutes. The preview itself remains read-only.
3. Review the counts and choose **Replace duplicate list**. `POST /exports/drive/duplicates/import` takes `fileId`, `connectionId` and `previewToken`. Website identity, data owner, destination connection and file ID must match the preview. MSGAPI rereads the CSV and current people and checks their fingerprints. A changed file/person or stale token requires another preview.
4. Inside a serializable SQL transaction, acquire the existing duplicate table's write lock, reread owned people and the old list, verify the preview fingerprints and replace only `WHERE UserId=@userId`. Names, dates, locations, import ownership and MatchType come from database records, never from browser-supplied rows. The old list and unrelated users' rows survive any failure. Verify the stored replacement before committing. No schema migration or person-record merge is performed.

The existing schema uses manually assigned DupeEntries IDs. The transaction allocates IDs under the table lock so concurrent owners cannot collide. `PersonID` contains FTMPersonView.Id. `Ident` is a stable owner-prefixed hash of the sorted tree combination, preventing CSV group labels or different owners' groups from colliding. MatchType retains the existing 1=paternal, 2=maternal, 0=unclassified meaning. Location text uses the same formatting helper as the existing generator.

If the response is lost, retrying the same approved report recognizes an already matching logical list without accumulating entries. If a different list has since been installed, the stale preview is rejected. The website clears stale previews on a 409 response and refreshes the control-panel counts after a successful import; the duplicate finder already refreshes from the network when opened.

SQL checks covered a 3,000-row/1,500-group replacement, preserving another owner's exact rows, imported PersonId versus database Id, repeated import, concurrent owners/ID allocation, changed people/lists, rollback after insert failure or connection change, trigger-altered values and explicit empty replacement. Replacement was tested only in disposable databases. No live DupeEntries rows were changed and no sample was promoted to a complete report. Restart MSGAPI through the user's IDE and refresh the website to load this code; do not launch a second background API on port 5001.

References: [Google web-server OAuth](https://developers.google.com/identity/protocols/oauth2/web-server), [Drive file scope](https://developers.google.com/workspace/drive/api/guides/api-specific-auth), [resumable uploads](https://developers.google.com/workspace/drive/api/guides/manage-uploads), [ASP.NET Data Protection key encryption](https://learn.microsoft.com/en-us/aspnet/core/security/data-protection/implementation/key-encryption-at-rest?view=aspnetcore-10.0).
