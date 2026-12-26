FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY Emprendemos.Api.csproj ./
RUN dotnet restore
COPY . ./
RUN dotnet publish Emprendemos.Api.csproj -c Release -o /app/publish --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app
RUN apt-get update \
    && apt-get install -y --no-install-recommends curl \
    && rm -rf /var/lib/apt/lists/* \
    && mkdir -p /data/files /home/app/.aspnet/DataProtection-Keys \
    && chown -R app:app /data /home/app/.aspnet
COPY --from=build /app/publish ./
USER app
EXPOSE 8080
ENTRYPOINT ["dotnet", "Emprendemos.Api.dll"]
