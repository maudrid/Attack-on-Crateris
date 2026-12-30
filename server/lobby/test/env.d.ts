// What the tests' own runtime has of the service (vitest.config.ts).
declare namespace Cloudflare {
	interface Env extends Pick<import("../src/index").Env, keyof import("../src/index").Env> {}
	interface GlobalProps {
		mainModule: typeof import("../src/index");
	}
}
