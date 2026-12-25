# Tres imágenes a partir de una compilación: --target server | client | importer
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS sdk
WORKDIR /repo
COPY global.json Directory.Build.props ./
COPY src/ src/

FROM sdk AS build-server
RUN dotnet publish src/YomiGassen.Server -c Release -o /out

FROM sdk AS build-importer
RUN dotnet publish src/YomiGassen.Importer -c Release -o /out

FROM sdk AS build-client
RUN dotnet publish src/YomiGassen.Client -c Release -o /out

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS server
WORKDIR /app
COPY --from=build-server /out .
USER $APP_UID
EXPOSE 8080
ENTRYPOINT ["dotnet", "YomiGassen.Server.dll"]

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS importer
WORKDIR /app
COPY --from=build-importer /out .
COPY data/ data/
USER $APP_UID
ENTRYPOINT ["dotnet", "YomiGassen.Importer.dll"]

FROM nginx:alpine AS client
COPY docker/nginx.conf /etc/nginx/conf.d/default.conf
COPY --from=build-client /out/wwwroot /usr/share/nginx/html
