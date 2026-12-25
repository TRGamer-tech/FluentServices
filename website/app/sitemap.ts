import type { MetadataRoute } from 'next';
import { siteUrl } from '@/lib/site';

export default function sitemap(): MetadataRoute.Sitemap {
  return ['', '/guide', '/changelog'].map(path => ({ url: siteUrl + path }));
}
