# KPI Workbook: one container, the .NET app serving the Angular build and the API. Data lives in /data (a volume).
FROM node:24-alpine AS web
WORKDIR /src/web
COPY web/package.json web/package-lock.json ./
RUN npm ci --no-audit --no-fund
COPY web/ ./
RUN npx ng build --output-path=/out/wwwroot

FROM mcr.microsoft.com/dotnet/sdk:8.0 AS api
WORKDIR /src
COPY global.json KpiWorkbook.sln ./
COPY src/KpiWorkbook.Api/KpiWorkbook.Api.csproj src/KpiWorkbook.Api/
COPY src/KpiWorkbook.SyncData/KpiWorkbook.SyncData.csproj src/KpiWorkbook.SyncData/
RUN dotnet restore src/KpiWorkbook.Api/KpiWorkbook.Api.csproj
COPY src/KpiWorkbook.SyncData/ src/KpiWorkbook.SyncData/
COPY src/KpiWorkbook.Api/ src/KpiWorkbook.Api/
RUN rm -rf src/KpiWorkbook.Api/wwwroot && dotnet publish src/KpiWorkbook.Api/KpiWorkbook.Api.csproj -c Release -o /app --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:8.0
WORKDIR /app
COPY --from=api /app ./
COPY --from=web /out/wwwroot/browser ./wwwroot
ENV ASPNETCORE_URLS=http://+:8080 DataFolder=/data
VOLUME /data
EXPOSE 8080
ENTRYPOINT ["dotnet", "KpiWorkbook.Api.dll"]
