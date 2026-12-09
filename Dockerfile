# API server. The client is a desktop program and is not in this image.
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /repo
COPY Directory.Build.props ./
COPY src/BadIdea.Contracts src/BadIdea.Contracts
COPY src/BadIdea.Server src/BadIdea.Server
# The seed data. The publish step puts the necessary files in /app/seed.
COPY filemaker-source/exports filemaker-source/exports
RUN dotnet publish src/BadIdea.Server -c Release -o /app

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=build /app ./
RUN mkdir /data && chown $APP_UID /data
USER $APP_UID
ENV Urls=http://0.0.0.0:8080 Database__Path=/data/badidea.db
EXPOSE 8080
VOLUME /data
ENTRYPOINT ["dotnet", "BadIdea.Server.dll"]
