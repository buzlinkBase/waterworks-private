import { useState, type ReactNode } from "react";
import { Dropdown, notification } from "antd";
import { BankOutlined, LockOutlined, SwapOutlined } from "@ant-design/icons";
import {
  availableProducts,
  getProduct,
  productUrl,
  type Product,
  type ProductKey,
} from "@onepunch/core/products/products";
import { useSubscriptionState } from "@onepunch/core/subscription/hooks/use-subscription-state";
import { isCompanyClosed } from "@onepunch/core/subscription/utils/company-lock";
import { withCompany } from "@onepunch/core/auth/adopt-company-from-url";
import { authStorage } from "@onepunch/core/auth/auth-storage";
import { useAuthUser } from "@onepunch/core/auth/use-auth-user";
import { authErrorMessage } from "@onepunch/core/auth/auth-error-message";
import { switchCompany } from "@onepunch/core/auth/switch-company";
import { Button } from "@onepunch/ui/components/button/button";
import { StatusScreen } from "@onepunch/ui/components/status-screen/status-screen";
import { PRODUCT_ICONS } from "@onepunch/ui/components/app-switcher/product-icons";

interface ProductGateProps {
  /** The app this page belongs to. */
  current: ProductKey;
  children: ReactNode;
}

// Copy of @onepunch/ui/components/product-gate: use that once this app is on a platform commit with it.

/**
 * Keeps a person out of an app the company's plan doesn't include, e.g. after switching to a
 * company they were invited to: shows the apps the company does have, to pick from. A closed
 * company (lapsed, suspended, on hold) is left to the app's own lock screens.
 */
export function ProductGate({ current, children }: ProductGateProps) {
  const { snapshot, lockFor } = useSubscriptionState();
  const product = getProduct(current);
  // While entitlements load (or can't be read) nothing is locked: the server still enforces.
  const excluded =
    !!product?.feature &&
    !!lockFor([product.feature]) &&
    !isCompanyClosed(snapshot) &&
    // An impersonation session lives only in this tab of this app.
    !authStorage.isImpersonating();

  if (!excluded) return children;
  return (
    <ProductChoice
      appName={product.name}
      choices={availableProducts((feature) => !lockFor([feature])).filter(
        (choice) => choice.key !== current,
      )}
    />
  );
}

function openProduct(key: ProductKey) {
  const url = productUrl(key);
  // The other app opens in this tab's company.
  if (url) window.location.assign(withCompany(url, authStorage.getTenantId()));
}

function ProductChoice({
  appName,
  choices,
}: {
  appName: string;
  choices: Product[];
}) {
  const user = useAuthUser();
  const [switching, setSwitching] = useState(false);
  const company = user?.tenantName ?? "This company";
  const otherCompanies = (user?.tenants ?? []).filter(
    (t) => t.tenantId !== user?.tenantId,
  );

  const switchTo = async (tenantId: string) => {
    setSwitching(true);
    try {
      await switchCompany(tenantId);
    } catch (err) {
      notification.error({
        message: "Couldn't switch company",
        description: authErrorMessage(
          err,
          "Could not switch to the selected company. Please try again.",
        ),
      });
      setSwitching(false);
    }
  };

  return (
    <StatusScreen
      tone="warning"
      icon={<LockOutlined />}
      title={`${company} doesn't include ${appName}`}
      subtitle={
        choices.length > 0
          ? "Choose an app to open instead."
          : "Switch to another company, or ask this company's owner to add it."
      }
      actions={
        otherCompanies.length > 0 ? (
          <Dropdown
            trigger={["click"]}
            menu={{
              className: "max-h-80 overflow-y-auto",
              items: otherCompanies.map((t) => ({
                key: t.tenantId,
                icon: <BankOutlined />,
                label: t.name,
                onClick: () => void switchTo(t.tenantId),
              })),
            }}
          >
            <Button icon={<SwapOutlined />} loading={switching}>
              Switch company
            </Button>
          </Dropdown>
        ) : undefined
      }
    >
      {choices.length > 0 && (
        <ul className="m-0 flex w-full max-w-sm list-none flex-col gap-2 p-0">
          {choices.map((choice) => (
            <li key={choice.key}>
              <button
                type="button"
                className="app-switcher-tile"
                onClick={() => openProduct(choice.key)}
              >
                <span className="app-switcher-tile-icon">
                  {PRODUCT_ICONS[choice.key]}
                </span>
                <span className="min-w-0 flex-1">
                  <span className="block text-sm font-semibold">
                    {choice.name}
                  </span>
                  <span className="block text-xs text-(--text-muted)">
                    {choice.description}
                  </span>
                </span>
              </button>
            </li>
          ))}
        </ul>
      )}
    </StatusScreen>
  );
}
