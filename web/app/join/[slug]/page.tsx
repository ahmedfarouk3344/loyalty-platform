import { JoinClient } from "./join-client";

/**
 * The public enrollment page. The route parameter is resolved on the server, so the client
 * component receives a plain slug and never has to read a hook that is only known at runtime.
 */
export default async function JoinPage({ params }: { params: Promise<{ slug: string }> }) {
  const { slug } = await params;

  return <JoinClient slug={slug} />;
}
