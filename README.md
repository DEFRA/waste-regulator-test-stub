# waste-regulator-test-stub

Dev-only stub that records the case completion events Case Management publishes, so integration tests can check them.

It reads its own SQS queue subscribed to the `waste_regulator_case_management_completion_events` topic. Each message body is stored in MongoDB exactly as received, keyed on `eventId`, so a redelivered message leaves one record. A message that can't be read stays on the queue and moves to the dead-letter queue after three receives.

| Endpoint | Behaviour |
|---|---|
| `GET /completion-events?caseId={id}` | Message bodies for the case, oldest first; `[]` when there are none |
| `GET /completion-events?sourceSystemId={id}` | The same, by source system id; both parameters together match both |
| `DELETE /completion-events?caseId={id}` | Deletes the matching events; also accepts `sourceSystemId` |
| `GET /health` | 200 while the service is running; this is what CDP's healthcheck calls |
| `GET /health/ready` | 200 when MongoDB and the queue are reachable, otherwise 503; the JSON body gives each check's status and any error |

Calling either completion events endpoint without `caseId` or `sourceSystemId` returns 400.

MongoDB deletes each event a day after it was received, so tests don't have to call DELETE.

To publish an event locally once compose is up, using the [AWS CLI](https://docs.aws.amazon.com/cli/latest/userguide/getting-started-install.html) (or the Nix dev shell below, which provides it):

```bash
AWS_ACCESS_KEY_ID=test AWS_SECRET_ACCESS_KEY=test AWS_REGION=eu-west-2 \
aws --endpoint-url=http://localhost:4566 sns publish \
  --topic-arn arn:aws:sns:eu-west-2:000000000000:waste_regulator_case_management_completion_events \
  --message '{"eventId":"event-1","caseId":"case-1","sourceSystemId":"declaration-1","payload":{"status":"Accepted"}}'
curl 'http://localhost:8085/completion-events?caseId=case-1'
```

### Calling the API with Bruno

The [Bruno](https://www.usebruno.com/) collection in [bruno/](bruno/) has a request for each endpoint, with local and cdp-dev environments.

To open it, run Bruno, click "Open collection" and select the [`bruno/`](bruno/) folder. The [collection documentation](bruno/opencollection.yml), shown in Bruno, covers setting it up for cdp-dev.

### Nix dev shell (optional)

[`flake.nix`](./flake.nix) provides a dev shell with the AWS CLI used above.

Run `nix develop`, or use [direnv](https://direnv.net/) (`direnv allow` once) to load it whenever you enter the repo. Put any local-only variables in `.envrc.local`, which git ignores.

The .NET SDK isn't in the shell: [`global.json`](./global.json) pins the exact version, which [mise](https://mise.jdx.dev/) or the dotnet installer can provide.

### Docker Compose

A Docker Compose template is in [compose.yml](compose.yml).

A local environment with:

- [Floci](https://floci.io) for AWS services, with the completion topic and the stub's queue
- [floci-ui](https://github.com/therealsocialproject/floci-ui) at http://localhost:3001 to see the topic and queues. Add `http://floci:4566` as an endpoint the first time, since its built-in endpoints don't exist here.
- Redis
- MongoDB
- [compass-web](https://hub.docker.com/r/haohanyang/compass-web) at http://localhost:8081 to see the stored events
- This service.

```bash
docker compose up --build -d
```

A more extensive setup is available in [github.com/DEFRA/cdp-local-environment](https://github.com/DEFRA/cdp-local-environment)

### MongoDB

#### MongoDB via Docker

See above.

```
docker compose up -d mongodb
```

#### MongoDB locally

Alternatively install MongoDB locally:

- Install [MongoDB](https://www.mongodb.com/docs/manual/tutorial/#installation) on your local machine
- Start MongoDB:
```bash
sudo mongod --dbpath ~/mongodb-cdp
```

#### MongoDB in CDP environments

In CDP environments a MongoDB instance is already set up
and the credentials exposed as enviromment variables.


### Inspect MongoDB

To inspect the Database and Collections locally:
```bash
mongosh
```

You can use the CDP Terminal to access the environments' MongoDB.

### Testing

The tests publish events to the completion topic and read them back from the HTTP API, as the integration tests using the stub will. Each one runs the whole app against a real mongod from [EphemeralMongo](https://github.com/asimmon/ephemeral-mongo) and an in-memory SNS and SQS from [InMemoryAws](https://github.com/justeattakeaway/InMemoryAws), set up like CDP's topic, queue, dead-letter queue and raw subscription. Nothing is mocked and Docker isn't needed.

```bash
dotnet test
````

### Running

Run CDP-Deployments application:
```bash
dotnet run --project WasteRegulatorTestStub --launch-profile Development
```

### SonarCloud

Example SonarCloud configuration are available in the GitHub Action workflows.

### Dependabot

We have added an example dependabot configuration file to the repository. You can enable it by renaming
the [.github/example.dependabot.yml](.github/example.dependabot.yml) to `.github/dependabot.yml`


### About the licence

The Open Government Licence (OGL) was developed by the Controller of Her Majesty's Stationery Office (HMSO) to enable
information providers in the public sector to license the use and re-use of their information under a common open
licence.

It is designed to encourage use and re-use of information freely and flexibly, with only a few conditions.
