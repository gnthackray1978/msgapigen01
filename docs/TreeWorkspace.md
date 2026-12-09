# Tree workspace

Open **FTM Trees List** (`/ftmtrees`) while signed into MayflowerMewsings. The workspace lists all trees owned by the signed-in data owner, across imports. It does not require a Google Drive connection.

## Finding and organising trees

**Tree name** and **Group** support partial, case-insensitive searches. Both filters apply together. Group search includes research groups, automatically recognised county names and existing file groups. Choose an import to narrow the list further. Inactive trees are hidden unless **Include inactive** is selected. The desktop list is paged in sets of 50; small screens use a tree selector and the same paging.

Select a tree to see its Groups, Counties, DNA segments and Notes. The existing Ancestry link importer is available from **Link to Ancestry**; valid saved UK family-tree links open from the tree's details.

**Research groups** belong to a data owner and can span several CSV imports. Create, rename, recolour or delete a group, and tick a tree's memberships independently. A tree can belong to any number of groups. Removing a group removes only its memberships; trees, links and DNA segments remain. Existing import/file groups remain visible separately.

**County groups** are derived when the workspace loads. A recognised historic UK or Irish county name in a person's birth location contributes to that tree's county membership. The alternate location also contributes when its description explicitly identifies a death or burial. Residence locations do not contribute. A person is counted once per county, even when born and buried there, and may count in several counties.

Recognition uses full county names and a small explicit alias list. It accepts punctuation-separated locations and known variants such as Devonshire. It does not infer counties from town names, geocode locations, repair source data or write to PlaceCache. Unknown locations remain unassigned. This is text recognition: ambiguous names and incomplete overseas addresses can still need review. The county catalogue and chromosome-length sources are cited in the corresponding source files.

## DNA segments

Record chromosome **1–22 or X**, start/end positions in **bp**, positive shared **cM**, genome build **GRCh37 or GRCh38**, and an optional maternal/paternal side, source and notes. Side defaults to **Unassigned**. Start may be zero; end must follow start and fit the reference chromosome. cM accepts up to three decimal places. Positions are retained as supplied; there is no build or coordinate-system conversion. Check the provider's genome build before entry.

The tree's segment panel supports add, edit and delete. CSV `SegInfo` values are available as original notes (up to 20 distinct values), rather than silently parsed into coordinates.

**DNA map** shows segments for the trees matching the current workspace search. Filter further by research group, genome build or side. Different builds are displayed separately. Chromosomes use a common bp scale; overlaps occupy separate lanes. A segment is drawn once even when its tree belongs to several groups. Selecting a segment shows its details and offers **Open tree**. Colours identify trees, or the selected research group; they do not establish an ancestral source. Very large maps are bounded at 50,000 segments per request; choose an import if needed.

Segments are stored in MSGAPI's database against stable `TreeRecord.Id` values. Google Drive is not required for editing them. Drive round-trip synchronisation, importing provider segment files and painting by dragging are separate future features.

## Tree notes

The **Notes** tab provides a multiline plain-text editor for each tree, with **Save notes** and **Discard changes** controls and a 10,000-character limit. Saved text retains its line breaks and spacing. Clear the editor and save to remove a note.

Unsaved drafts stay with their tree when switching trees or tabs within the workspace. A dot on the Notes tab marks a draft, and failed saves retain it for retry. Drafts are held in the page's memory; save before refreshing or closing the page. Notes are read and written only through the authenticated workspace endpoints, and are not exposed through the legacy public tree list.

## CSV updates and deletion

The existing **Update CSV** workflow retains matching tree IDs. Research memberships, DNA segments, notes and Ancestry links therefore survive replacement of the imported person records. A missing subtree becomes inactive and retains its metadata. If it returns in a subsequent update, it reactivates with the same metadata. County groups follow the new person locations on refresh.

Deleting an import removes its trees and cascades to their research memberships and segments. The owner's research group definitions remain available for other trees.

## Deployment and verification

Apply `Mayflower.Core/Data/Sql/20261208_AddTreeWorkspace.sql` to the same database used by MSGAPI. The script is repeatable and adds three tables: `DNA.ResearchGroup`, `DNA.TreeResearchGroup` and `DNA.TreeDnaSegment`. It does not create example groups or alter imported people. The earlier `AncestryLink` and `IsActive` migrations are prerequisites. Restart MSGAPI and refresh/rebuild the client after deployment.

Also apply the repeatable `Mayflower.Core/Data/Sql/20261208_AddTreeRecordNotes.sql` migration for the Notes tab. It adds `TreeRecord.Notes`, with an empty default for existing and newly imported trees. `GET /trees/workspace/{treeId}` includes the selected tree's notes; `PUT /trees/workspace/{treeId}/notes` saves `{ "notes": "text" }` for an owned tree.

Workspace endpoints are under `/trees/workspace`. Every endpoint uses the existing site authentication scheme and resolves the data owner from the authenticated account mapping. SQL reads and writes check ownership of both imports and trees. Research membership updates affect one tree/group pair; segment updates affect one owned tree/segment pair. Group names and positions are validated, and failed writes retain their previous state.

Feature checks:

```powershell
$env:PLACEAPI_TEST_CSV_LOCALDB = '1'
.\.dotnet\dotnet.exe test Mayflower.Tests/Mayflower.Tests.csproj --filter 'FullyQualifiedName~TreeWorkspaceTests|FullyQualifiedName~PersonCsvImporterTests|FullyQualifiedName~ApiEndpointTests'
```

Use a temporary `-p:OutDir=...` if the running API locks normal outputs. SQL tests create and drop disposable LocalDB databases and never read application credentials.

From the MayflowerMewsings directory, run `node tests/tree-workspace.cjs` and `node tests/ancestry-links.cjs`. These simulate API responses and do not change live records. The workspace stylesheet uses the same narrow Parcel CSS transformer workaround as the control panel, avoiding the inherited legacy PostCSS incompatibility without changing dependencies.
