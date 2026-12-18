FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY global.json Directory.Build.props NuGet.config ./
COPY backend/ backend/
RUN dotnet restore backend/src/Dumbo.Api/Dumbo.Api.csproj --locked-mode --configfile NuGet.config
RUN dotnet restore backend/src/Dumbo.Reports/Dumbo.Reports.csproj --locked-mode --configfile NuGet.config
RUN dotnet publish backend/src/Dumbo.Api/Dumbo.Api.csproj -c Release --no-restore -o /app/publish /p:UseAppHost=false
# The report worker ships in the same image and runs in its own container with another entrypoint.
RUN dotnet publish backend/src/Dumbo.Reports/Dumbo.Reports.csproj -c Release --no-restore -o /app/publish/reportes /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app
COPY --from=build /app/publish ./
ENV ASPNETCORE_HTTP_PORTS=8080
EXPOSE 8080
# Product images directory: mounted as a volume and must be writable by the non-root user
RUN mkdir -p /data/product-images && chown $APP_UID /data/product-images
ENV ProductImages__Path=/data/product-images

USER $APP_UID
ENTRYPOINT ["dotnet", "Dumbo.Api.dll"]
