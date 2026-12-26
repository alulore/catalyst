import { createClient } from "../../Snapshots/edge-cases";
import type { ApiResult, Base, Links_Self, ProblemDetail } from "../../Snapshots/edge-cases";

export async function describedErrors(): Promise<unknown> {
    const { error } = await createClient().post.reserveItem({ id: "1" });

    if (error?.status === 400 && error.body && "fields" in error.body) {
        const fields: Record<string, string[]> = error.body.fields;
        // @ts-expect-error missingId belongs to the 404 body
        return [fields, error.body.missingId];
    }

    // @ts-expect-error the status decides which body it is
    return error?.body?.fields;
}

export async function exactStatusesOnly(): Promise<string | undefined> {
    const { error } = await createClient().post.releaseItem({ id: "1" });
    // @ts-expect-error there is no such field
    error?.body?.missingID;
    if (error?.status === 404) {
        // @ts-expect-error the server may answer without the described body
        error.body.missingId;
        return error.body?.missingId;
    }
    return error?.detail;
}

export async function defaultError(): Promise<Links_Self | undefined> {
    const result = await createClient().get.successAndDefault();
    return result.error?.body;
}

function unwrap<T>(result: ApiResult<T>): T {
    if (result.error) {
        const problem: ProblemDetail = result.error;
        throw new Error(problem.detail);
    }
    return result.data;
}

export async function codeWrittenBeforeErrorsWereDescribed(): Promise<Base> {
    const client = createClient();
    const annotated: ApiResult<void> = await client.post.reserveItem({ id: "1" });
    const fake: typeof client.post.reserveItem = async () => ({ data: null, error: { status: 500, title: "Fake" } });
    const passedBack: Awaited<ReturnType<typeof client.post.reserveItem>> = annotated;
    if (passedBack.error?.status === 520 || (await fake({ id: "1" })).error?.title) {
        unwrap(annotated);
    }
    return unwrap(await client.get.successAndDefault());
}
