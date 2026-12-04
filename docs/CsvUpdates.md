# Updating an existing CSV import

In the control panel's **Imports** tab, expand **Update existing CSV**, choose the existing CSV import, choose the replacement file, then click **Replace selected CSV data**. The filename can change. Only CSV imports belonging to the signed-in website account are offered.

The existing import ID and selected status are retained. People are replaced as a complete snapshot: all incoming person IDs and parent references are remapped together. CSV-provided coordinates are used as before; any missing coordinates can be processed with the place tools after the update. Previously calculated person coordinates are not merged into the replacement snapshot.

Subtrees match by name within that import and user, using the database's name comparison. Matching rows keep their `TreeRecord.Id`, Ancestry link, group memberships, `Located` flag and existing `Origin` information. Their person counts and cM are refreshed. New names get new tree records. Missing names keep their records, links and memberships with `IsActive=0` and `PersonCount=0`. If the same name returns, the existing record is reactivated. A rename is treated as one missing tree and one new tree; there is no guessed name matching. Ambiguous existing tree names block the update.

The import's automatic filename group follows a changed filename; other groups are retained. Missing trees' memberships remain stored. Normal tree lists, tree counts and Ancestry matching exclude inactive records. Drive exports contain the replacement people, so they do not include the removed snapshot.

Duplicate groups containing replaced people are removed in full, including their paired entries in other imports belonging to the same user. Unaffected duplicate groups and other users' data remain. Old imported duplicate-result CSVs must be regenerated against a fresh export because their person IDs are no longer current. Relationships and person-origin mappings for the replaced import are cleared, and place/duplicate processing flags are reset.

The complete CSV is staged and validated before publication. Replacement, tree updates, derived-data cleanup and metadata changes run in one transaction. A validation error, failed database write or cancelled request before commit leaves the previous import intact.

## Deployment

Run both repeatable SQL updates against each target genealogy database before restarting MSGAPI:

- `Mayflower.Core/Data/Sql/20261204_AddTreeRecordAncestryLink.sql`
- `Mayflower.Core/Data/Sql/20261204_AddTreeRecordIsActive.sql`

The second adds a non-nullable `bit` column and marks existing trees active. It does not replace any imported people. The update endpoints require the existing website sign-in and `DriveExport` user mapping, as the Ancestry-link endpoints do; no Drive connection is required.

The configured development database received the active-status migration on 4 December 2026. Its 456 existing trees were active afterwards; person and saved-link counts were unchanged. No CSV replacement was run against that database during setup.

Endpoints: `GET /data/persons/csv/imports` lists owned CSV imports; `PUT /data/persons/csv/{importId}?fileName=updated.csv` accepts the CSV as its `text/csv` body. The existing `POST /data/persons/csv` continues to create a separate import.
