# Built from the output of `dotnet publish` (see run.sh), so no SDK image is needed.
FROM mcr.microsoft.com/dotnet/aspnet:10.0@sha256:222759b391a1aaf241166672c8f99b2d4ada452e7b5319f3c6e8f265a37b5ad4
WORKDIR /app
COPY .work/publish/LoginApp/ .
ENV ASPNETCORE_HTTP_PORTS=8080 DEMO_DB=/tmp/login.db DEMO_MODE=1
ENTRYPOINT ["dotnet", "LoginApp.dll"]
