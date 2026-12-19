FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /source
COPY src/MovieApi/MovieApi.csproj src/MovieApi/
# Only the native files for this system. With those for all systems, the image is hundreds of megabytes larger.
RUN dotnet restore src/MovieApi --use-current-runtime
# In its own step, so a change in the code does not download the model again.
RUN dotnet build src/MovieApi --no-restore -t:DownloadMovieEncoder
COPY src/MovieApi/ src/MovieApi/
RUN dotnet publish src/MovieApi -c Release -o /app --no-restore --use-current-runtime --no-self-contained

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=build /app .
# Built-in non-root user of the .NET images.
USER $APP_UID
EXPOSE 8080
ENTRYPOINT ["dotnet", "MovieApi.dll"]
