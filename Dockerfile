# Multi-stage build: SDK to publish, slim ASP.NET runtime to run.
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
# Set by Docker to the platform being built (amd64 or arm64). Publishing for that platform only keeps
# Magick.NET's native libraries for other systems (Windows, macOS, Alpine, ...) out of the image.
ARG TARGETARCH
WORKDIR /src

COPY global.json ./
COPY PurposeOriginal.Api/PurposeOriginal.Api.csproj PurposeOriginal.Api/
RUN dotnet restore PurposeOriginal.Api/PurposeOriginal.Api.csproj --os linux -a $TARGETARCH

COPY PurposeOriginal.Api/ PurposeOriginal.Api/
RUN dotnet publish PurposeOriginal.Api/PurposeOriginal.Api.csproj -c Release -o /app/publish --no-restore \
    --os linux -a $TARGETARCH --self-contained false

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app
COPY --from=build /app/publish .

# Run as the image's built-in non-root user.
USER $APP_UID
ENV ASPNETCORE_HTTP_PORTS=8080
EXPOSE 8080

ENTRYPOINT ["dotnet", "PurposeOriginal.Api.dll"]
