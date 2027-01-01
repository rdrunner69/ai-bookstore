# Deployment settings

## Environment
`ASPNETCORE_ENVIRONMENT` must not be `Development` on a public site. Only Development serves
stories in or under a folder named `templates-draft`.

## HTTPS (every environment except Development)
The site sends HSTS, redirects HTTP to HTTPS and marks the antiforgery cookie `Secure`.

**Azure App Service:** no extra app setting is needed. The app detects App Service by
`WEBSITE_SITE_NAME`, reads `X-Forwarded-Proto` from the front end and redirects to port 443.
Also turn on **HTTPS Only** in the App Service settings.

**Local Production run:** use an HTTPS address, for example after `dotnet dev-certs https --trust`:

    dotnet run --no-launch-profile --urls "https://localhost:7045;http://localhost:5155"

with `ASPNETCORE_ENVIRONMENT=Production`. With an HTTP address only, the personalise page
answers 500, because the `Secure` cookie cannot be issued over HTTP.

**Another reverse proxy that ends TLS:** the forwarded scheme is not trusted by default. Set
`ASPNETCORE_FORWARDEDHEADERS_ENABLED=true` only if the app can be reached through that proxy
alone, and set `ASPNETCORE_HTTPS_PORT=443`.
