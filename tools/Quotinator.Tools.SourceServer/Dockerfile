# The source server automated-testing documents control (#462). A test tool: never part of the shipped
# image, which docker/Dockerfile builds from src/ only.
#
#   docker build -f tools/Quotinator.Tools.SourceServer/Dockerfile -t quotinator-source-server:local .
#
# Run as `app`, the non-root user every .NET 8+ Linux image includes: it listens on 8080 and writes nothing,
# so it needs no privilege. (The application's own image still runs as root; #545.)

FROM mcr.microsoft.com/dotnet/sdk:11.0 AS build
WORKDIR /src

COPY Directory.Build.props Directory.Packages.props .editorconfig ./
COPY tools/Quotinator.Tools.SourceServer/ tools/Quotinator.Tools.SourceServer/
RUN dotnet publish tools/Quotinator.Tools.SourceServer/Quotinator.Tools.SourceServer.csproj \
    --configuration Release \
    --output /app/publish

FROM mcr.microsoft.com/dotnet/aspnet:11.0 AS runtime
WORKDIR /app
EXPOSE 8080
USER app

COPY --from=build /app/publish .

ENTRYPOINT ["dotnet", "Quotinator.Tools.SourceServer.dll"]
