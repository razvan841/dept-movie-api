FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /source
COPY src/MovieApi/MovieApi.csproj src/MovieApi/
RUN dotnet restore src/MovieApi
COPY src/MovieApi/ src/MovieApi/
RUN dotnet publish src/MovieApi -c Release -o /app --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=build /app .
# Built-in non-root user of the .NET images.
USER $APP_UID
EXPOSE 8080
ENTRYPOINT ["dotnet", "MovieApi.dll"]
