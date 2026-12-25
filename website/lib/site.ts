export const repo = 'TRGamer-tech/FluentServices';
export const repoUrl = `https://github.com/${repo}`;
export const siblingUrl = 'https://github.com/TRGamer-tech/FluentTaskScheduler';
export const coffeeUrl = 'https://buymeacoffee.com/t.r.g';

const host = process.env.VERCEL_PROJECT_PRODUCTION_URL;
export const siteUrl = host ? `https://${host}` : 'http://localhost:3000';
