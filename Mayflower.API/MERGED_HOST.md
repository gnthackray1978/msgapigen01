# Mayflower.API

This host replaces API and ImportAPI. Existing REST paths and `/graphql` remain
unchanged. Both `DELETE /ged/delete/{importId}` and `DELETE /ged/delete` (with a
JSON integer body) are supported, as are `/ged/selection` and `/ged/status`.
`POST /geocode/encode` retains API's batch operation; `POST /geocode` accepts the
legacy `GeoCodeResultModel` body and runs its Amount/Delay geocoding request.
API's working data-processing handlers replace ImportAPI's placeholder responses.
GED upload retains API's file validation.

The notification hub remains at `/hub/msgnotificationhub`; routing is case
insensitive, including the former `/hub/MsgNotificationHub` spelling. Log output
publishes both `Notify` and the existing `announce`/`crud`/`refresh` messages.
`Update`, `broadcastMessage`, `echo`, and the legacy connection message remain.

The import manager's static files are served from this host, with API requests
and SignalR connections using the current origin. Some historical JavaScript
helpers target endpoints neither original host implemented; this merge does not
add those endpoints.

## Hosting

The default remains API's self-hosted SignalR. To use ImportAPI's Azure SignalR
arrangement, set the Azure App Service application setting
`SignalR__UseAzureSignalR=true`. The connection string is obtained from the same
`MSGConfigHelper.SigRConnStr` configuration previously used by ImportAPI.
The existing API configuration selection, JWT authentication, CORS policy,
UserSecretsId, and GraphQL setup are retained.

Both existing publish profiles are retained and now publish this combined host.
Deploy to msgapigen01 for the main API. To preserve the old input hostname without
changing clients, the combined host can also be deployed to msgapiinput01; use
the same Azure SignalR service across instances so notifications reach clients
connected to either hostname. No Azure resources or website settings are changed
by this source merge. Alternatively update the MayflowerMewsings production hub
URL from msgapiinput01 to msgapigen01 when retiring the old host.

CSV schema scripts remain under Mayflower.Core/Data/Sql; they are not applied
automatically. See CSV_IMPORT.md for upload details.
