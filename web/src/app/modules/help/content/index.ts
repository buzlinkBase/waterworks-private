import type { HelpArticle } from "../models/help-article.model";
import { START_ARTICLES } from "./start";
import { SETUP_ARTICLES } from "./setup";
import { BILLING_ARTICLES } from "./billing";
import { CASHIER_ARTICLES } from "./cashier";
import { MAINTENANCE_ARTICLES } from "./maintenance";
import { APPROVER_ARTICLES } from "./approvers";

/** Every guide in Water Works' Help Center, in reading order within each tab. */
export const HELP_ARTICLES: HelpArticle[] = [...START_ARTICLES, ...SETUP_ARTICLES, ...BILLING_ARTICLES, ...CASHIER_ARTICLES, ...MAINTENANCE_ARTICLES, ...APPROVER_ARTICLES];
