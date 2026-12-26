import { createClient } from "../../Snapshots/edge-cases";
import { createClient as createMuseumClient } from "../../Snapshots/museum";
import { createClient as createSpotifyClient } from "../../Snapshots/spotify";

export async function valuesArePassedByName(id: string, signal?: AbortSignal): Promise<void> {
    const client = createClient();
    await client.get.ping();
    await client.get.ping({ headers: { authorization: "Bearer t" }, signal });
    await client.get.itemsId({ id, apiVersion: "1", queryId: "q", signal });
    await createSpotifyClient().get.recommendations({
        seedArtists: "a",
        seedGenres: "g",
        seedTracks: "t",
        targetValence: 0.8,
    });

    // @ts-expect-error apiVersion is required
    await client.get.itemsId({ id });
    // @ts-expect-error a misspelled name
    await client.get.ping({ header: {} });
    // @ts-expect-error there is no such value
    await client.get.itemsId({ id, apiVersion: "1", dryRun: true });
}

export async function callsWithValuesInAFixedOrderDoNotCompile(headers: Record<string, string>): Promise<void> {
    const client = createClient();
    const museum = createMuseumClient();
    const item = { "x-trace": "t" };

    // @ts-expect-error a required path value
    await client.get.avatar("me");
    // @ts-expect-error a body
    await client.post.items(item);
    // @ts-expect-error a text body
    await client.put.notes("hello");
    // @ts-expect-error several values
    await client.get.itemsId("1", "v2", 25);
    // @ts-expect-error only headers
    await client.get.ping(headers);
    // @ts-expect-error headers after a blank
    await client.get.ping(undefined, new AbortController().signal);
    // @ts-expect-error an optional query value
    await museum.get.museumHours("2024-01-01");
}
